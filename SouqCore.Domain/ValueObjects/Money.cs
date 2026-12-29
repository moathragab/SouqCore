using SouqCore.Domain.Common;

namespace SouqCore.Domain.ValueObjects;

/// <summary>
/// Immutable non-negative monetary value with currency safety and exact cent-level commission splitting.
/// </summary>
public readonly record struct Money
{
    public const string DefaultCurrency = "USD";

    public decimal Amount { get; }
    public string Currency { get; }

    private Money(decimal amount, string currency)
    {
        Amount = amount;
        Currency = currency;
    }

    public static Money Zero(string currency = DefaultCurrency) =>
        new(0m, NormalizeCurrency(currency));

    public static Money Of(decimal amount, string currency = DefaultCurrency)
    {
        if (amount < 0m)
        {
            throw new DomainRuleViolationException(
                "MONEY_NEGATIVE",
                $"Monetary amount cannot be negative ({amount}).");
        }

        return new Money(decimal.Round(amount, 2, MidpointRounding.AwayFromZero), NormalizeCurrency(currency));
    }

    public Money Multiply(int quantity)
    {
        if (quantity < 0)
        {
            throw new DomainRuleViolationException(
                "QUANTITY_NEGATIVE",
                $"Quantity cannot be negative ({quantity}).");
        }

        return Of(Amount * quantity, Currency);
    }

    /// <summary>
    /// Splits this monetary amount into platform fee and vendor net so PlatformFee + VendorNet == Amount exactly.
    /// </summary>
    public (Money PlatformFee, Money VendorNet) AllocateCommission(decimal commissionRate)
    {
        if (commissionRate < 0m || commissionRate > 0.50m)
        {
            throw new DomainRuleViolationException(
                "COMMISSION_OUT_OF_RANGE",
                $"Commission rate must be between 0.00 and 0.50 (received {commissionRate}).");
        }

        var fee = decimal.Round(Amount * commissionRate, 2, MidpointRounding.AwayFromZero);
        var net = Amount - fee;
        return (new Money(fee, Currency), new Money(net, Currency));
    }

    public static Money operator +(Money left, Money right)
    {
        EnsureSameCurrency(left, right);
        return new Money(left.Amount + right.Amount, left.Currency);
    }

    public static Money operator -(Money left, Money right)
    {
        EnsureSameCurrency(left, right);
        if (left.Amount < right.Amount)
        {
            throw new DomainRuleViolationException(
                "MONEY_UNDERFLOW",
                $"Cannot subtract {right.Amount} {right.Currency} from {left.Amount} {left.Currency}.");
        }

        return new Money(left.Amount - right.Amount, left.Currency);
    }

    public override string ToString() => $"{Amount:0.00} {Currency}";

    private static void EnsureSameCurrency(Money left, Money right)
    {
        if (!string.Equals(left.Currency, right.Currency, StringComparison.Ordinal))
        {
            throw new DomainRuleViolationException(
                "CURRENCY_MISMATCH",
                $"Currency mismatch: '{left.Currency}' vs '{right.Currency}'.");
        }
    }

    private static string NormalizeCurrency(string currency)
    {
        if (string.IsNullOrWhiteSpace(currency))
        {
            throw new DomainRuleViolationException("CURRENCY_REQUIRED", "Currency code is required.");
        }

        var normalized = currency.Trim().ToUpperInvariant();
        if (normalized.Length != 3 || !normalized.All(char.IsAsciiLetterUpper))
        {
            throw new DomainRuleViolationException(
                "CURRENCY_INVALID",
                $"Currency '{currency}' must be a 3-letter ISO code.");
        }

        return normalized;
    }
}
