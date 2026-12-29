using SouqCore.Domain.Common;

namespace SouqCore.Domain.Entities;

/// <summary>
/// Customer shopping cart aggregate supporting multi-vendor line items.
/// </summary>
public sealed class Cart : AggregateRoot
{
    public const int MaxQuantityPerLine = 50;

    private readonly List<CartItem> _items = [];

    public Guid CustomerId { get; private set; }
    public DateTimeOffset UpdatedAtUtc { get; private set; }
    public IReadOnlyCollection<CartItem> Items => _items.AsReadOnly();

    private Cart() { }

    public static Cart Create(Guid customerId, DateTimeOffset utcNow)
    {
        if (customerId == Guid.Empty)
        {
            throw new DomainRuleViolationException("CART_CUSTOMER_REQUIRED", "CustomerId is required.");
        }

        return new Cart
        {
            Id = Guid.NewGuid(),
            CustomerId = customerId,
            UpdatedAtUtc = utcNow
        };
    }

    public void AddItem(Guid productId, Guid vendorStoreId, int quantity, DateTimeOffset utcNow)
    {
        ValidateIds(productId, vendorStoreId);
        if (quantity <= 0)
        {
            throw new DomainRuleViolationException("CART_QTY_INVALID", "Quantity must be greater than zero.");
        }

        var existing = _items.FirstOrDefault(i => i.ProductId == productId);
        if (existing is not null)
        {
            var nextQty = existing.Quantity + quantity;
            EnsureMaxLineLimit(nextQty);
            existing.SetQuantity(nextQty);
        }
        else
        {
            EnsureMaxLineLimit(quantity);
            _items.Add(new CartItem(Id, productId, vendorStoreId, quantity));
        }

        UpdatedAtUtc = utcNow;
    }

    public void UpdateItemQuantity(Guid productId, int quantity, DateTimeOffset utcNow)
    {
        var existing = _items.FirstOrDefault(i => i.ProductId == productId)
            ?? throw new DomainRuleViolationException("CART_ITEM_NOT_FOUND", $"Product '{productId}' is not in the cart.");

        if (quantity <= 0)
        {
            _items.Remove(existing);
        }
        else
        {
            EnsureMaxLineLimit(quantity);
            existing.SetQuantity(quantity);
        }

        UpdatedAtUtc = utcNow;
    }

    public void RemoveItem(Guid productId, DateTimeOffset utcNow)
    {
        var existing = _items.FirstOrDefault(i => i.ProductId == productId);
        if (existing is null) return;

        _items.Remove(existing);
        UpdatedAtUtc = utcNow;
    }

    public void Clear(DateTimeOffset utcNow)
    {
        _items.Clear();
        UpdatedAtUtc = utcNow;
    }

    private static void ValidateIds(Guid productId, Guid vendorStoreId)
    {
        if (productId == Guid.Empty || vendorStoreId == Guid.Empty)
        {
            throw new DomainRuleViolationException("CART_IDS_REQUIRED", "ProductId and VendorStoreId are required.");
        }
    }

    private static void EnsureMaxLineLimit(int qty)
    {
        if (qty > MaxQuantityPerLine)
        {
            throw new DomainRuleViolationException(
                "CART_MAX_QTY_EXCEEDED",
                $"Maximum quantity per product line is {MaxQuantityPerLine}.");
        }
    }
}

public sealed class CartItem : Entity
{
    public Guid CartId { get; private set; }
    public Guid ProductId { get; private set; }
    public Guid VendorStoreId { get; private set; }
    public int Quantity { get; private set; }

    private CartItem() { }

    internal CartItem(Guid cartId, Guid productId, Guid vendorStoreId, int quantity)
    {
        Id = Guid.NewGuid();
        CartId = cartId;
        ProductId = productId;
        VendorStoreId = vendorStoreId;
        Quantity = quantity;
    }

    internal void SetQuantity(int quantity) => Quantity = quantity;
}
