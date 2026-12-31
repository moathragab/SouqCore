using FluentValidation;
using SouqCore.Application.Abstractions;
using SouqCore.Application.Common;
using SouqCore.Domain.Entities;
using SouqCore.Domain.Enums;
using SouqCore.Domain.ValueObjects;

namespace SouqCore.Application.Features.Auth;

public sealed record AuthUserDto(
    Guid Id,
    string Email,
    string FullName,
    UserRole Role,
    Guid? VendorStoreId,
    VendorStatus? VendorStatus,
    string? VendorNameEn,
    string? VendorNameAr);

public sealed record AuthSessionResponse(AuthUserDto User, AuthTokens Tokens);

public sealed record DemoAccountDto(
    string Email,
    string FullName,
    UserRole Role,
    string? VendorSlug,
    string? VendorNameEn,
    string? VendorNameAr,
    VendorStatus? VendorStatus);

public sealed record RegisterCustomerCommand(
    string Email,
    string FullName,
    string Password) : ICommand<AuthSessionResponse>;

public sealed class RegisterCustomerValidator : AbstractValidator<RegisterCustomerCommand>
{
    public RegisterCustomerValidator()
    {
        RuleFor(x => x.Email).NotEmpty().EmailAddress().MaximumLength(160);
        RuleFor(x => x.FullName).NotEmpty().MinimumLength(2).MaximumLength(120);
        RuleFor(x => x.Password)
            .NotEmpty()
            .MinimumLength(8)
            .Matches("[A-Z]").WithMessage("Password must contain an uppercase letter.")
            .Matches("[a-z]").WithMessage("Password must contain a lowercase letter.")
            .Matches("[0-9]").WithMessage("Password must contain a digit.");
    }
}

internal sealed class RegisterCustomerHandler(
    IUserRepository users,
    ICartRepository carts,
    IRefreshTokenRepository refreshTokens,
    IUnitOfWork unitOfWork,
    IPasswordHasher passwordHasher,
    IJwtTokenService jwtTokens,
    IClock clock,
    IPlatformSettingRepository? settings = null) : ICommandHandler<RegisterCustomerCommand, AuthSessionResponse>
{
    public async Task<AuthSessionResponse> HandleAsync(RegisterCustomerCommand command, CancellationToken ct)
    {
        if (settings is not null)
        {
            var cfg = await settings.GetAsync(ct);
            if (cfg is { MaintenanceModeEnabled: true })
            {
                throw new ForbiddenAppException("MAINTENANCE_MODE", "Account registration is temporarily paused during scheduled maintenance.");
            }
            if (cfg is { RegistrationOpen: false })
            {
                throw new ForbiddenAppException("REGISTRATION_PAUSED", "New account registration is currently paused.");
            }
        }

        var normalizedEmail = command.Email.Trim().ToLowerInvariant();
        if (await users.ExistsByEmailAsync(normalizedEmail, ct))
        {
            throw new ConflictAppException("EMAIL_EXISTS", $"Email '{normalizedEmail}' is already registered.");
        }

        var now = clock.UtcNow;
        var user = User.Create(
            normalizedEmail,
            command.FullName,
            passwordHasher.Hash(command.Password),
            UserRole.Customer,
            now);
        var cart = Cart.Create(user.Id, now);
        var tokens = jwtTokens.CreateTokens(user, null);
        var refreshEntity = RefreshToken.Create(user.Id, jwtTokens.HashRefreshToken(tokens.RefreshToken), now);

        await unitOfWork.ExecuteInTransactionAsync(async token =>
        {
            await users.AddAsync(user, token);
            await carts.AddAsync(cart, token);
            await refreshTokens.AddAsync(refreshEntity, token);
            await unitOfWork.SaveChangesAsync(token);
            return true;
        }, ct);

        return new AuthSessionResponse(AuthSessionMapper.MapUser(user, null), tokens);
    }
}

public sealed record RegisterVendorCommand(
    string Email,
    string FullName,
    string Password,
    string StoreSlug,
    string StoreNameEn,
    string StoreNameAr,
    string DescriptionEn,
    string DescriptionAr) : ICommand<AuthSessionResponse>;

public sealed class RegisterVendorValidator : AbstractValidator<RegisterVendorCommand>
{
    public RegisterVendorValidator()
    {
        RuleFor(x => x.Email).NotEmpty().EmailAddress().MaximumLength(160);
        RuleFor(x => x.FullName).NotEmpty().MinimumLength(2).MaximumLength(120);
        RuleFor(x => x.Password)
            .NotEmpty()
            .MinimumLength(8)
            .Matches("[A-Z]").WithMessage("Password must contain an uppercase letter.")
            .Matches("[a-z]").WithMessage("Password must contain a lowercase letter.")
            .Matches("[0-9]").WithMessage("Password must contain a digit.");
        RuleFor(x => x.StoreSlug).NotEmpty().MinimumLength(3).MaximumLength(64);
        RuleFor(x => x.StoreNameEn).NotEmpty().MaximumLength(120);
        RuleFor(x => x.StoreNameAr).NotEmpty().MaximumLength(120);
        RuleFor(x => x.DescriptionEn).MaximumLength(500);
        RuleFor(x => x.DescriptionAr).MaximumLength(500);
    }
}

internal sealed class RegisterVendorHandler(
    IUserRepository users,
    IVendorStoreRepository stores,
    IRefreshTokenRepository refreshTokens,
    IUnitOfWork unitOfWork,
    IPasswordHasher passwordHasher,
    IJwtTokenService jwtTokens,
    IClock clock,
    IPlatformSettingRepository? settings = null) : ICommandHandler<RegisterVendorCommand, AuthSessionResponse>
{
    public async Task<AuthSessionResponse> HandleAsync(RegisterVendorCommand command, CancellationToken ct)
    {
        var defaultCommission = VendorStore.DefaultCommissionRate;
        if (settings is not null)
        {
            var cfg = await settings.GetAsync(ct);
            if (cfg is { MaintenanceModeEnabled: true })
            {
                throw new ForbiddenAppException("MAINTENANCE_MODE", "Vendor registration is temporarily paused during scheduled maintenance.");
            }
            if (cfg is { RegistrationOpen: false })
            {
                throw new ForbiddenAppException("REGISTRATION_PAUSED", "New vendor registration is currently paused.");
            }
            if (cfg is not null && cfg.DefaultCommissionRate is >= 0m and <= 0.50m)
            {
                defaultCommission = cfg.DefaultCommissionRate;
            }
        }

        var normalizedEmail = command.Email.Trim().ToLowerInvariant();
        if (await users.ExistsByEmailAsync(normalizedEmail, ct))
        {
            throw new ConflictAppException("EMAIL_EXISTS", $"Email '{normalizedEmail}' is already registered.");
        }

        var slug = Slug.Of(command.StoreSlug);
        if (await stores.ExistsBySlugAsync(slug.Value, ct))
        {
            throw new ConflictAppException("STORE_SLUG_EXISTS", $"Store slug '{slug.Value}' is already taken.");
        }

        var now = clock.UtcNow;
        var user = User.Create(
            normalizedEmail,
            command.FullName,
            passwordHasher.Hash(command.Password),
            UserRole.Vendor,
            now);

        var store = VendorStore.Create(
            user.Id,
            slug,
            command.StoreNameEn,
            command.StoreNameAr,
            command.DescriptionEn,
            command.DescriptionAr,
            now,
            commissionRate: defaultCommission,
            autoApprove: false);

        var tokens = jwtTokens.CreateTokens(user, store.Id);
        var refreshEntity = RefreshToken.Create(user.Id, jwtTokens.HashRefreshToken(tokens.RefreshToken), now);

        await unitOfWork.ExecuteInTransactionAsync(async token =>
        {
            await users.AddAsync(user, token);
            await stores.AddAsync(store, token);
            await refreshTokens.AddAsync(refreshEntity, token);
            await unitOfWork.SaveChangesAsync(token);
            return true;
        }, ct);

        return new AuthSessionResponse(AuthSessionMapper.MapUser(user, store), tokens);
    }
}
