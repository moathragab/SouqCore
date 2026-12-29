using System.Text.RegularExpressions;
using SouqCore.Domain.Common;

namespace SouqCore.Domain.ValueObjects;

/// <summary>
/// Validated uppercase SKU identifier (3-32 alphanumeric or hyphen characters).
/// </summary>
public readonly partial record struct SkuCode
{
    public string Value { get; }

    private SkuCode(string value) => Value = value;

    public static SkuCode Of(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            throw new DomainRuleViolationException("SKU_REQUIRED", "SKU code is required.");
        }

        var normalized = raw.Trim().ToUpperInvariant();
        if (!SkuPattern().IsMatch(normalized))
        {
            throw new DomainRuleViolationException(
                "SKU_INVALID",
                $"SKU '{raw}' must be 3-32 uppercase letters, digits, or hyphens.");
        }

        return new SkuCode(normalized);
    }

    public override string ToString() => Value;

    [GeneratedRegex("^[A-Z0-9-]{3,32}$")]
    private static partial Regex SkuPattern();
}

/// <summary>
/// Validated lowercase URL slug for vendor storefronts.
/// </summary>
public readonly partial record struct Slug
{
    public string Value { get; }

    private Slug(string value) => Value = value;

    public static Slug Of(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            throw new DomainRuleViolationException("SLUG_REQUIRED", "Store slug is required.");
        }

        var normalized = raw.Trim().ToLowerInvariant();
        if (normalized.Length > 64 || !SlugPattern().IsMatch(normalized))
        {
            throw new DomainRuleViolationException(
                "SLUG_INVALID",
                $"Slug '{raw}' must be lowercase alphanumeric segments separated by single hyphens.");
        }

        return new Slug(normalized);
    }

    public override string ToString() => Value;

    [GeneratedRegex("^[a-z0-9]+(?:-[a-z0-9]+)*$")]
    private static partial Regex SlugPattern();
}
