using FluentValidation;
using SouqCore.Application.Abstractions;
using SouqCore.Application.Common;
using SouqCore.Domain.Entities;
using SouqCore.Domain.Enums;

namespace SouqCore.Application.Features.Auth;

public sealed record LoginCommand(string Email, string Password) : ICommand<AuthSessionResponse>;

public sealed class LoginValidator : AbstractValidator<LoginCommand>
{
    public LoginValidator()
    {
        RuleFor(x => x.Email).NotEmpty().EmailAddress();
        RuleFor(x => x.Password).NotEmpty();
    }
}

internal sealed class LoginHandler(
    IUserRepository users,
    IVendorStoreRepository stores,
    IRefreshTokenRepository refreshTokens,
    IUnitOfWork unitOfWork,
    IPasswordHasher passwordHasher,
    IJwtTokenService jwtTokens,
    IClock clock) : ICommandHandler<LoginCommand, AuthSessionResponse>
{
    public async Task<AuthSessionResponse> HandleAsync(LoginCommand command, CancellationToken ct)
    {
        var email = command.Email.Trim().ToLowerInvariant();
        var user = await users.GetByEmailAsync(email, ct)
            ?? throw new UnauthorizedAppException("INVALID_CREDENTIALS", "Invalid email or password.");

        if (!user.IsActive)
        {
            throw new ForbiddenAppException("USER_INACTIVE", "This account has been deactivated.");
        }

        if (string.IsNullOrEmpty(user.PasswordHash) || !passwordHasher.Verify(command.Password, user.PasswordHash))
        {
            throw new UnauthorizedAppException("INVALID_CREDENTIALS", "Invalid email or password.");
        }

        return await AuthSessionMapper.IssuePersistedSessionAsync(user, stores, refreshTokens, unitOfWork, jwtTokens, clock.UtcNow, ct);
    }
}

public sealed record GoogleLoginCommand(string IdToken) : ICommand<AuthSessionResponse>;

public sealed class GoogleLoginValidator : AbstractValidator<GoogleLoginCommand>
{
    public GoogleLoginValidator()
    {
        RuleFor(x => x.IdToken).NotEmpty().MinimumLength(10);
    }
}

internal sealed class GoogleLoginHandler(
    IGoogleTokenValidator googleValidator,
    IUserRepository users,
    ICartRepository carts,
    IVendorStoreRepository stores,
    IRefreshTokenRepository refreshTokens,
    IUnitOfWork unitOfWork,
    IJwtTokenService jwtTokens,
    IClock clock,
    IPlatformSettingRepository? settings = null) : ICommandHandler<GoogleLoginCommand, AuthSessionResponse>
{
    public async Task<AuthSessionResponse> HandleAsync(GoogleLoginCommand command, CancellationToken ct)
    {
        var info = await googleValidator.ValidateIdTokenAsync(command.IdToken, ct)
            ?? throw new UnauthorizedAppException("GOOGLE_TOKEN_INVALID", "Google ID token could not be verified.");

        var normalizedEmail = info.Email.Trim().ToLowerInvariant();
        var now = clock.UtcNow;
        var user = await users.GetByEmailAsync(normalizedEmail, ct);

        if (user is null)
        {
            if (settings is not null)
            {
                var cfg = await settings.GetAsync(ct);
                if (cfg is { MaintenanceModeEnabled: true })
                {
                    throw new ForbiddenAppException("MAINTENANCE_MODE", "Account registration is temporarily paused during maintenance.");
                }
                if (cfg is { RegistrationOpen: false })
                {
                    throw new ForbiddenAppException("REGISTRATION_PAUSED", "New account registration is currently paused.");
                }
            }

            user = User.Create(
                normalizedEmail,
                string.IsNullOrWhiteSpace(info.FullName) ? normalizedEmail.Split('@')[0] : info.FullName,
                passwordHash: string.Empty,
                UserRole.Customer,
                now,
                googleSubject: info.Subject);
            var cart = Cart.Create(user.Id, now);

            await unitOfWork.ExecuteInTransactionAsync(async token =>
            {
                await users.AddAsync(user, token);
                await carts.AddAsync(cart, token);
                await unitOfWork.SaveChangesAsync(token);
                return true;
            }, ct);
        }
        else
        {
            if (!user.IsActive)
            {
                throw new ForbiddenAppException("USER_INACTIVE", "This account has been deactivated.");
            }

            if (string.IsNullOrEmpty(user.GoogleSubject))
            {
                if (user.Role != UserRole.Customer)
                {
                    throw new ForbiddenAppException(
                        "GOOGLE_LINK_FORBIDDEN",
                        "Staff and vendor accounts must sign in with email and password.");
                }

                user.LinkGoogleSubject(info.Subject);
                await unitOfWork.SaveChangesAsync(ct);
            }
            else if (!string.Equals(user.GoogleSubject, info.Subject, StringComparison.Ordinal))
            {
                throw new ForbiddenAppException(
                    "GOOGLE_ACCOUNT_MISMATCH",
                    "Google identity does not match the linked account.");
            }
        }

        return await AuthSessionMapper.IssuePersistedSessionAsync(user, stores, refreshTokens, unitOfWork, jwtTokens, now, ct);
    }
}

/// <summary>
/// Rotates an active refresh token; detects replay of an already-revoked token and revokes all user sessions.
/// </summary>
public sealed record RefreshTokenCommand(string RefreshToken) : ICommand<AuthSessionResponse>;

public sealed class RefreshTokenValidator : AbstractValidator<RefreshTokenCommand>
{
    public RefreshTokenValidator()
    {
        RuleFor(x => x.RefreshToken).NotEmpty();
    }
}

internal sealed class RefreshTokenHandler(
    IRefreshTokenRepository refreshTokens,
    IUserRepository users,
    IVendorStoreRepository stores,
    IUnitOfWork unitOfWork,
    IJwtTokenService jwtTokens,
    IClock clock) : ICommandHandler<RefreshTokenCommand, AuthSessionResponse>
{
    public async Task<AuthSessionResponse> HandleAsync(RefreshTokenCommand command, CancellationToken ct)
    {
        var now = clock.UtcNow;
        var incomingHash = jwtTokens.HashRefreshToken(command.RefreshToken.Trim());
        var stored = await refreshTokens.GetByTokenHashAsync(incomingHash, ct)
            ?? throw new UnauthorizedAppException("REFRESH_TOKEN_INVALID", "Refresh token is invalid.");

        if (stored.IsRevoked)
        {
            // Token reuse attack detection: revoke all sessions for this user immediately
            await refreshTokens.RevokeAllForUserAsync(stored.UserId, now, ct);
            await unitOfWork.SaveChangesAsync(ct);
            throw new UnauthorizedAppException("REFRESH_TOKEN_REUSED", "Refresh token reuse detected. All sessions revoked.");
        }

        if (stored.IsExpiredAt(now))
        {
            throw new UnauthorizedAppException("REFRESH_TOKEN_EXPIRED", "Refresh token has expired.");
        }

        var user = await users.GetByIdAsync(stored.UserId, ct)
            ?? throw new UnauthorizedAppException("USER_NOT_FOUND", "User account no longer exists.");

        if (!user.IsActive)
        {
            throw new ForbiddenAppException("USER_INACTIVE", "This account has been deactivated.");
        }

        VendorStore? store = user.Role == UserRole.Vendor
            ? await stores.GetByOwnerUserIdAsync(user.Id, ct)
            : null;

        var newTokens = jwtTokens.CreateTokens(user, store?.Id);
        var newHash = jwtTokens.HashRefreshToken(newTokens.RefreshToken);
        var nextEntity = RefreshToken.Create(user.Id, newHash, now);

        await unitOfWork.ExecuteInTransactionAsync(async token =>
        {
            stored.Revoke(now, replacedByTokenHash: newHash);
            await refreshTokens.AddAsync(nextEntity, token);
            await unitOfWork.SaveChangesAsync(token);
            return true;
        }, ct);

        return new AuthSessionResponse(AuthSessionMapper.MapUser(user, store), newTokens);
    }
}

public sealed record LogoutCommand(string? RefreshToken) : ICommand<bool>;

internal sealed class LogoutHandler(
    IRefreshTokenRepository refreshTokens,
    IUnitOfWork unitOfWork,
    IJwtTokenService jwtTokens,
    IClock clock) : ICommandHandler<LogoutCommand, bool>
{
    public async Task<bool> HandleAsync(LogoutCommand command, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(command.RefreshToken)) return true;

        var hash = jwtTokens.HashRefreshToken(command.RefreshToken.Trim());
        var stored = await refreshTokens.GetByTokenHashAsync(hash, ct);
        if (stored is null || stored.IsRevoked) return true;

        stored.Revoke(clock.UtcNow);
        await unitOfWork.SaveChangesAsync(ct);
        return true;
    }
}

/// <summary>
/// Allows instant 1-click demo login for Customer, Vendor, or Admin demo accounts when enabled.
/// </summary>
public sealed record DemoLoginCommand(UserRole Role, string? Email = null) : ICommand<AuthSessionResponse>;

internal sealed class DemoLoginHandler(
    IDemoAuthOptions demoOptions,
    IUserRepository users,
    IVendorStoreRepository stores,
    IRefreshTokenRepository refreshTokens,
    IUnitOfWork unitOfWork,
    IJwtTokenService jwtTokens,
    IClock clock) : ICommandHandler<DemoLoginCommand, AuthSessionResponse>
{
    public async Task<AuthSessionResponse> HandleAsync(DemoLoginCommand command, CancellationToken ct)
    {
        if (!demoOptions.Enabled)
        {
            throw new ForbiddenAppException("DEMO_LOGIN_DISABLED", "Demo login is disabled in this environment.");
        }

        User? user;
        if (!string.IsNullOrWhiteSpace(command.Email))
        {
            var normalizedDemoEmail = command.Email.Trim().ToLowerInvariant();
            if (!OfficialDemoCatalog.IsOfficialDemoEmail(normalizedDemoEmail))
            {
                throw new ForbiddenAppException("DEMO_ACCOUNT_ONLY", "One-click demo login is restricted to curated demo accounts.");
            }
            user = await users.GetByEmailAsync(normalizedDemoEmail, ct);
            if (user is not null && user.Role != command.Role)
            {
                throw new ForbiddenAppException("DEMO_ROLE_MISMATCH", "Demo account does not match requested role.");
            }
        }
        else
        {
            var roleUsers = await users.ListByRoleAsync(command.Role, ct);
            user = roleUsers.FirstOrDefault(u => u.IsActive && OfficialDemoCatalog.IsOfficialDemoEmail(u.Email))
                ?? roleUsers.FirstOrDefault(u => u.IsActive);
        }

        if (user is null || !user.IsActive)
        {
            throw new NotFoundAppException("DEMO_USER_NOT_FOUND", $"No active demo account found for role '{command.Role}'.");
        }

        return await AuthSessionMapper.IssuePersistedSessionAsync(user, stores, refreshTokens, unitOfWork, jwtTokens, clock.UtcNow, ct);
    }
}

internal static class OfficialDemoCatalog
{
    public static readonly HashSet<string> Emails = new(StringComparer.OrdinalIgnoreCase)
    {
        "customer@souqcore.dev",
        "sara@souqcore.dev",
        "admin@souqcore.dev",
        "vendor.nord@souqcore.dev",
        "vendor.kinetik@souqcore.dev",
        "vendor.atelier@souqcore.dev",
        "vendor.pending@souqcore.dev"
    };

    public static bool IsOfficialDemoEmail(string? email) =>
        !string.IsNullOrWhiteSpace(email) && Emails.Contains(email.Trim());
}

public sealed record GetDemoAccountsQuery : IQuery<IReadOnlyList<DemoAccountDto>>;

internal sealed class GetDemoAccountsHandler(
    IDemoAuthOptions demoOptions,
    IUserRepository users,
    IVendorStoreRepository stores) : IQueryHandler<GetDemoAccountsQuery, IReadOnlyList<DemoAccountDto>>
{
    public async Task<IReadOnlyList<DemoAccountDto>> HandleAsync(GetDemoAccountsQuery query, CancellationToken ct)
    {
        if (!demoOptions.Enabled) return [];

        var customers = await users.ListByRoleAsync(UserRole.Customer, ct);
        var vendors = await users.ListByRoleAsync(UserRole.Vendor, ct);
        var admins = await users.ListByRoleAsync(UserRole.Admin, ct);
        var storeByOwner = (await stores.ListAllAsync(null, ct)).ToDictionary(s => s.OwnerUserId);

        var result = new List<DemoAccountDto>();
        foreach (var u in customers.Concat(admins).Concat(vendors)
                     .Where(u => u.IsActive && OfficialDemoCatalog.IsOfficialDemoEmail(u.Email)))
        {
            storeByOwner.TryGetValue(u.Id, out var store);
            result.Add(new DemoAccountDto(
                u.Email,
                u.FullName,
                u.Role,
                store?.Slug.Value,
                store?.NameEn,
                store?.NameAr,
                store?.Status));
        }

        return result;
    }
}

public sealed record GetCurrentUserQuery : IQuery<AuthUserDto>;

internal sealed class GetCurrentUserHandler(
    ICurrentUserService currentUser,
    IUserRepository users,
    IVendorStoreRepository stores) : IQueryHandler<GetCurrentUserQuery, AuthUserDto>
{
    public async Task<AuthUserDto> HandleAsync(GetCurrentUserQuery query, CancellationToken ct)
    {
        var userId = currentUser.RequireUserId();
        var user = await users.GetByIdAsync(userId, ct)
            ?? throw new UnauthorizedAppException("USER_NOT_FOUND", "Authenticated user was not found.");

        if (!user.IsActive)
        {
            throw new ForbiddenAppException("USER_INACTIVE", "This account has been deactivated.");
        }

        VendorStore? store = null;
        if (user.Role == UserRole.Vendor)
        {
            store = await stores.GetByOwnerUserIdAsync(user.Id, ct);
        }

        return AuthSessionMapper.MapUser(user, store);
    }
}

internal static class AuthSessionMapper
{
    public static async Task<AuthSessionResponse> IssuePersistedSessionAsync(
        User user,
        IVendorStoreRepository stores,
        IRefreshTokenRepository refreshTokens,
        IUnitOfWork unitOfWork,
        IJwtTokenService jwtTokens,
        DateTimeOffset now,
        CancellationToken ct)
    {
        VendorStore? store = user.Role == UserRole.Vendor
            ? await stores.GetByOwnerUserIdAsync(user.Id, ct)
            : null;

        var tokens = jwtTokens.CreateTokens(user, store?.Id);
        var refreshEntity = RefreshToken.Create(user.Id, jwtTokens.HashRefreshToken(tokens.RefreshToken), now);
        await refreshTokens.AddAsync(refreshEntity, ct);
        await unitOfWork.SaveChangesAsync(ct);

        return new AuthSessionResponse(MapUser(user, store), tokens);
    }

    public static AuthUserDto MapUser(User user, VendorStore? store) =>
        new(
            user.Id,
            user.Email,
            user.FullName,
            user.Role,
            store?.Id,
            store?.Status,
            store?.NameEn,
            store?.NameAr);
}
