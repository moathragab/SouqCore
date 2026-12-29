using SouqCore.Domain.Common;
using SouqCore.Domain.ValueObjects;

namespace SouqCore.Tests.Domain;

public class MoneyAndIdentifiersTests
{
    [Fact]
    public void Money_AllocateCommission_Preserves_Exact_Total_To_The_Cent()
    {
        var subtotal = Money.Of(100.01m, "usd");
        var (platformFee, vendorNet) = subtotal.AllocateCommission(0.10m);

        Assert.Equal("USD", subtotal.Currency);
        Assert.Equal(10.00m, platformFee.Amount);
        Assert.Equal(90.01m, vendorNet.Amount);
        Assert.Equal(subtotal, platformFee + vendorNet);
    }

    [Fact]
    public void Money_Rejects_Negative_Amount_And_Currency_Mismatch()
    {
        var negEx = Assert.Throws<DomainRuleViolationException>(() => Money.Of(-1m));
        Assert.Equal("MONEY_NEGATIVE", negEx.Code);

        var usd = Money.Of(10m, "USD");
        var egp = Money.Of(10m, "EGP");
        var mismatchEx = Assert.Throws<DomainRuleViolationException>(() => _ = usd + egp);
        Assert.Equal("CURRENCY_MISMATCH", mismatchEx.Code);
    }

    [Fact]
    public void Money_Subtraction_Prevents_Underflow()
    {
        var small = Money.Of(10m);
        var large = Money.Of(25m);

        var ex = Assert.Throws<DomainRuleViolationException>(() => _ = small - large);
        Assert.Equal("MONEY_UNDERFLOW", ex.Code);
    }

    [Fact]
    public void SkuCode_And_Slug_Normalize_And_Validate()
    {
        var sku = SkuCode.Of("  aura-01 ");
        var slug = Slug.Of("  Nord-Studio  ");

        Assert.Equal("AURA-01", sku.Value);
        Assert.Equal("nord-studio", slug.Value);

        Assert.Throws<DomainRuleViolationException>(() => SkuCode.Of("x"));
        Assert.Throws<DomainRuleViolationException>(() => Slug.Of("bad slug!"));
    }
}
