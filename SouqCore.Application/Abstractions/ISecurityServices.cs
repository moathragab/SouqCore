using SouqCore.Application.Common;
using SouqCore.Domain.Entities;
using SouqCore.Domain.Enums;

namespace SouqCore.Application.Abstractions;

public interface ICurrentUserService
{
    bool IsAuthenticated { get; }
    Guid? UserId { get; }
    UserRole? Role { get; }
    Guid? VendorStoreId { get; }

    Guid RequireUserId() =>
        UserId ?? throw new UnauthorizedAppException("AUTH_REQUIRED", "Authentication is required.");

    void RequireRole(params UserRole[] allowedRoles)
    {
        if (!IsAuthenticated || Role is null)
        {
            throw new UnauthorizedAppException("AUTH_REQUIRED", "Authentication is required.");
        }

        if (!allowedRoles.Contains(Role.Value))
        {
            throw new ForbiddenAppException(
                "ROLE_FORBIDDEN",
                $"Role '{Role}' is not permitted to perform this action.");
        }
    }

    Guid RequireVendorStoreId()
    {
        RequireRole(UserRole.Vendor);
        return VendorStoreId
            ?? throw new ForbiddenAppException("VENDOR_STORE_MISSING", "No vendor store is linked to this account.");
    }
}

public interface IPasswordHasher
{
    string Hash(string password);
    bool Verify(string password, string passwordHash);
}

public sealed record AuthTokens(string AccessToken, string RefreshToken, DateTimeOffset ExpiresAtUtc);

public interface IJwtTokenService
{
    AuthTokens CreateTokens(User user, Guid? vendorStoreId);
    string HashRefreshToken(string rawRefreshToken);
}

public sealed record GoogleUserInfo(string Subject, string Email, string FullName);

public interface IGoogleTokenValidator
{
    Task<GoogleUserInfo?> ValidateIdTokenAsync(string idToken, CancellationToken ct);
}

public interface IDemoAuthOptions
{
    bool Enabled { get; }
}
