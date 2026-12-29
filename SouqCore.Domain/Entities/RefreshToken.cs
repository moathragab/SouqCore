using SouqCore.Domain.Common;

namespace SouqCore.Domain.Entities;

/// <summary>
/// Persisted refresh token supporting strict rotation and replay-reuse revocation.
/// </summary>
public sealed class RefreshToken : Entity
{
    public static readonly TimeSpan DefaultLifetime = TimeSpan.FromDays(14);

    public Guid UserId { get; private set; }
    public string TokenHash { get; private set; } = string.Empty;
    public DateTimeOffset CreatedAtUtc { get; private set; }
    public DateTimeOffset ExpiresAtUtc { get; private set; }
    public DateTimeOffset? RevokedAtUtc { get; private set; }
    public string? ReplacedByTokenHash { get; private set; }

    private RefreshToken() { }

    public static RefreshToken Create(
        Guid userId,
        string tokenHash,
        DateTimeOffset utcNow,
        TimeSpan? lifetime = null)
    {
        if (userId == Guid.Empty)
            throw new DomainRuleViolationException("REFRESH_USER_REQUIRED", "UserId is required.");
        if (string.IsNullOrWhiteSpace(tokenHash))
            throw new DomainRuleViolationException("REFRESH_HASH_REQUIRED", "TokenHash is required.");

        var ttl = lifetime ?? DefaultLifetime;
        if (ttl <= TimeSpan.Zero)
            throw new DomainRuleViolationException("REFRESH_TTL_INVALID", "Refresh token lifetime must be positive.");

        return new RefreshToken
        {
            Id = Guid.NewGuid(),
            UserId = userId,
            TokenHash = tokenHash.Trim(),
            CreatedAtUtc = utcNow,
            ExpiresAtUtc = utcNow.Add(ttl)
        };
    }

    public bool IsRevoked => RevokedAtUtc.HasValue;

    public bool IsExpiredAt(DateTimeOffset utcNow) => utcNow >= ExpiresAtUtc;

    public bool IsActiveAt(DateTimeOffset utcNow) => !IsRevoked && !IsExpiredAt(utcNow);

    public void Revoke(DateTimeOffset utcNow, string? replacedByTokenHash = null)
    {
        if (IsRevoked) return;
        RevokedAtUtc = utcNow;
        ReplacedByTokenHash = string.IsNullOrWhiteSpace(replacedByTokenHash) ? null : replacedByTokenHash.Trim();
    }
}
