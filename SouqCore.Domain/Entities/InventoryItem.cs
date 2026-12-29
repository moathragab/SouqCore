using SouqCore.Domain.Common;
using SouqCore.Domain.Enums;

namespace SouqCore.Domain.Entities;

/// <summary>
/// Tracks live sellable and temporarily reserved stock per product with optimistic concurrency support.
/// </summary>
public sealed class InventoryItem
{
    public Guid ProductId { get; private set; }
    public int AvailableQuantity { get; private set; }
    public int ReservedQuantity { get; private set; }
    public int LowStockThreshold { get; private set; }
    public uint RowVersion { get; private set; }
    public DateTimeOffset UpdatedAtUtc { get; private set; }

    public bool IsLowStock => AvailableQuantity <= LowStockThreshold;

    private InventoryItem() { }

    public static InventoryItem Create(
        Guid productId,
        int initialAvailableQuantity,
        int lowStockThreshold,
        DateTimeOffset utcNow)
    {
        if (productId == Guid.Empty)
        {
            throw new DomainRuleViolationException("INVENTORY_PRODUCT_REQUIRED", "ProductId is required.");
        }

        if (initialAvailableQuantity < 0)
        {
            throw new DomainRuleViolationException("INVENTORY_NEGATIVE", "Available stock cannot be negative.");
        }

        if (lowStockThreshold < 0)
        {
            throw new DomainRuleViolationException("THRESHOLD_NEGATIVE", "Low stock threshold cannot be negative.");
        }

        return new InventoryItem
        {
            ProductId = productId,
            AvailableQuantity = initialAvailableQuantity,
            ReservedQuantity = 0,
            LowStockThreshold = lowStockThreshold,
            UpdatedAtUtc = utcNow
        };
    }

    public void Reserve(int quantity, DateTimeOffset utcNow)
    {
        if (quantity <= 0)
        {
            throw new DomainRuleViolationException("QUANTITY_INVALID", "Reservation quantity must be positive.");
        }

        if (AvailableQuantity < quantity)
        {
            throw new InsufficientStockException(ProductId, quantity, AvailableQuantity);
        }

        AvailableQuantity -= quantity;
        ReservedQuantity += quantity;
        UpdatedAtUtc = utcNow;
    }

    public void CommitReservation(int quantity, DateTimeOffset utcNow)
    {
        if (quantity <= 0)
        {
            throw new DomainRuleViolationException("QUANTITY_INVALID", "Commit quantity must be positive.");
        }

        if (ReservedQuantity < quantity)
        {
            throw new DomainRuleViolationException(
                "RESERVATION_UNDERFLOW",
                $"Cannot commit {quantity} units; only {ReservedQuantity} units are reserved for '{ProductId}'.");
        }

        ReservedQuantity -= quantity;
        UpdatedAtUtc = utcNow;
    }

    public void ReleaseReservation(int quantity, DateTimeOffset utcNow)
    {
        if (quantity <= 0)
        {
            throw new DomainRuleViolationException("QUANTITY_INVALID", "Release quantity must be positive.");
        }

        if (ReservedQuantity < quantity)
        {
            throw new DomainRuleViolationException(
                "RESERVATION_UNDERFLOW",
                $"Cannot release {quantity} units; only {ReservedQuantity} units are reserved for '{ProductId}'.");
        }

        ReservedQuantity -= quantity;
        AvailableQuantity += quantity;
        UpdatedAtUtc = utcNow;
    }

    public void Restock(int addedQuantity, DateTimeOffset utcNow)
    {
        if (addedQuantity <= 0)
        {
            throw new DomainRuleViolationException("RESTOCK_INVALID", "Restock delta must be positive.");
        }

        AvailableQuantity += addedQuantity;
        UpdatedAtUtc = utcNow;
    }

    public void SetAvailableQuantity(int newQuantity, DateTimeOffset utcNow)
    {
        if (newQuantity < 0)
        {
            throw new DomainRuleViolationException("INVENTORY_NEGATIVE", "Available stock cannot be negative.");
        }

        AvailableQuantity = newQuantity;
        UpdatedAtUtc = utcNow;
    }
}

/// <summary>
/// Time-boxed stock hold created during checkout and released automatically upon expiry or cancellation.
/// </summary>
public sealed class InventoryReservation : Entity
{
    public static readonly TimeSpan DefaultHoldDuration = TimeSpan.FromMinutes(15);

    public Guid MasterOrderId { get; private set; }
    public Guid ProductId { get; private set; }
    public int Quantity { get; private set; }
    public ReservationStatus Status { get; private set; }
    public DateTimeOffset ExpiresAtUtc { get; private set; }
    public DateTimeOffset CreatedAtUtc { get; private set; }
    public DateTimeOffset? ResolvedAtUtc { get; private set; }

    private InventoryReservation() { }

    public static InventoryReservation Create(
        Guid masterOrderId,
        Guid productId,
        int quantity,
        DateTimeOffset utcNow,
        TimeSpan? duration = null)
    {
        if (masterOrderId == Guid.Empty || productId == Guid.Empty)
        {
            throw new DomainRuleViolationException("RESERVATION_KEYS_REQUIRED", "Order and Product IDs are required.");
        }

        if (quantity <= 0)
        {
            throw new DomainRuleViolationException("QUANTITY_INVALID", "Reservation quantity must be positive.");
        }

        var hold = duration ?? DefaultHoldDuration;
        if (hold <= TimeSpan.Zero)
        {
            throw new DomainRuleViolationException("RESERVATION_TTL_INVALID", "Hold duration must be positive.");
        }

        return new InventoryReservation
        {
            Id = Guid.NewGuid(),
            MasterOrderId = masterOrderId,
            ProductId = productId,
            Quantity = quantity,
            Status = ReservationStatus.Active,
            CreatedAtUtc = utcNow,
            ExpiresAtUtc = utcNow.Add(hold)
        };
    }

    public bool IsExpiredAt(DateTimeOffset utcNow) =>
        Status == ReservationStatus.Active && utcNow >= ExpiresAtUtc;

    public void Commit(DateTimeOffset utcNow) => Transition(ReservationStatus.Committed, utcNow);

    public void Release(DateTimeOffset utcNow) => Transition(ReservationStatus.Released, utcNow);

    public void Expire(DateTimeOffset utcNow) => Transition(ReservationStatus.Expired, utcNow);

    private void Transition(ReservationStatus target, DateTimeOffset utcNow)
    {
        if (Status != ReservationStatus.Active)
        {
            throw new InvalidStateTransitionException(
                "RESERVATION_NOT_ACTIVE",
                $"Cannot transition reservation from '{Status}' to '{target}'.");
        }

        Status = target;
        ResolvedAtUtc = utcNow;
    }
}
