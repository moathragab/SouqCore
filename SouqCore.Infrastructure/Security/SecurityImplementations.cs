using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Google.Apis.Auth;
using Microsoft.Extensions.Configuration;
using Microsoft.IdentityModel.Tokens;
using SouqCore.Application.Abstractions;
using SouqCore.Domain.Entities;

namespace SouqCore.Infrastructure.Security;

/// <summary>
/// PBKDF2-SHA256 password hasher with 16-byte random salt and constant-time comparison.
/// </summary>
internal sealed class Pbkdf2PasswordHasher : IPasswordHasher
{
    private const int SaltBytes = 16;
    private const int KeyBytes = 32;
    private const int Iterations = 100_000;

    public string Hash(string password)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(password);
        var salt = RandomNumberGenerator.GetBytes(SaltBytes);
        var key = Rfc2898DeriveBytes.Pbkdf2(password, salt, Iterations, HashAlgorithmName.SHA256, KeyBytes);
        return $"PBKDF2${Iterations}${Convert.ToBase64String(salt)}${Convert.ToBase64String(key)}";
    }

    public bool Verify(string password, string passwordHash)
    {
        if (string.IsNullOrEmpty(password) || string.IsNullOrEmpty(passwordHash)) return false;

        var parts = passwordHash.Split('$');
        if (parts.Length != 4 || parts[0] != "PBKDF2") return false;
        if (!int.TryParse(parts[1], out var iterations) || iterations < 10_000) return false;

        try
        {
            var salt = Convert.FromBase64String(parts[2]);
            var expected = Convert.FromBase64String(parts[3]);
            var actual = Rfc2898DeriveBytes.Pbkdf2(password, salt, iterations, HashAlgorithmName.SHA256, expected.Length);
            return CryptographicOperations.FixedTimeEquals(actual, expected);
        }
        catch
        {
            return false;
        }
    }
}

/// <summary>
/// Issues HMAC-SHA256 JWT access tokens and cryptographically random SHA-256 hashed refresh tokens.
/// </summary>
public sealed class JwtTokenService(IConfiguration configuration, IClock clock) : IJwtTokenService
{
    public const string VendorStoreClaimType = "vendor_store_id";

    public AuthTokens CreateTokens(User user, Guid? vendorStoreId)
    {
        var signingKey = configuration["Jwt:SigningKey"]
            ?? "SouqCore_Dev_Signing_Key_Change_In_Production_32Chars!";
        if (signingKey.Length < 32)
        {
            throw new InvalidOperationException("Jwt:SigningKey must be at least 32 characters.");
        }

        var issuer = configuration["Jwt:Issuer"] ?? "SouqCore";
        var audience = configuration["Jwt:Audience"] ?? "SouqCoreClients";
        var now = clock.UtcNow;
        var expiresAt = now.AddMinutes(30);

        var claims = new List<Claim>
        {
            new(JwtRegisteredClaimNames.Sub, user.Id.ToString()),
            new(ClaimTypes.NameIdentifier, user.Id.ToString()),
            new(JwtRegisteredClaimNames.Email, user.Email),
            new(ClaimTypes.Name, user.FullName),
            new(ClaimTypes.Role, user.Role.ToString())
        };

        if (vendorStoreId.HasValue)
        {
            claims.Add(new Claim(VendorStoreClaimType, vendorStoreId.Value.ToString()));
        }

        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(signingKey));
        var creds = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);

        var token = new JwtSecurityToken(
            issuer: issuer,
            audience: audience,
            claims: claims,
            notBefore: now.UtcDateTime,
            expires: expiresAt.UtcDateTime,
            signingCredentials: creds);

        var accessToken = new JwtSecurityTokenHandler().WriteToken(token);
        var refreshToken = Convert.ToBase64String(RandomNumberGenerator.GetBytes(48))
            .Replace('+', '-')
            .Replace('/', '_')
            .TrimEnd('=');

        return new AuthTokens(accessToken, refreshToken, expiresAt);
    }

    public string HashRefreshToken(string rawRefreshToken)
    {
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(rawRefreshToken));
        return Convert.ToHexString(bytes);
    }
}

internal sealed class GoogleTokenValidator(IConfiguration configuration) : IGoogleTokenValidator
{
    public async Task<GoogleUserInfo?> ValidateIdTokenAsync(string idToken, CancellationToken ct)
    {
        var audiences = new[]
        {
            configuration["Google:ClientId"],
            configuration["Google:AndroidClientId"],
            configuration["Google:IosClientId"]
        }
        .Where(x => !string.IsNullOrWhiteSpace(x))
        .Select(x => x!.Trim())
        .Distinct(StringComparer.Ordinal)
        .ToArray();

        if (audiences.Length == 0) return null;

        try
        {
            var payload = await GoogleJsonWebSignature.ValidateAsync(
                idToken,
                new GoogleJsonWebSignature.ValidationSettings { Audience = audiences });

            if (payload is null || string.IsNullOrWhiteSpace(payload.Email) || !payload.EmailVerified) return null;
            return new GoogleUserInfo(payload.Subject, payload.Email, payload.Name ?? payload.Email);
        }
        catch
        {
            return null;
        }
    }
}
