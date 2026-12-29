using SouqCore.Domain.Common;
using SouqCore.Domain.Entities;
using SouqCore.Domain.Enums;

namespace SouqCore.Tests.Domain;

public class InventoryAndReservationTests
{
    [Fact]
    public void Reserve_Commit_And_Release_Maintain_Exact_Stock_Counts()
    {
        var now = DateTimeOffset.UtcNow;
        var item = InventoryItem.Create(Guid.NewGuid(), initialAvailableQuantity: 5, lowStockThreshold: 2, now);

        item.Reserve(3, now);
        Assert.Equal(2, item.AvailableQuantity);
        Assert.Equal(3, item.ReservedQuantity);
        Assert.True(item.IsLowStock);

        item.CommitReservation(2, now.AddMinutes(1));
        Assert.Equal(2, item.AvailableQuantity);
        Assert.Equal(1, item.ReservedQuantity);

        item.ReleaseReservation(1, now.AddMinutes(16));
        Assert.Equal(3, item.AvailableQuantity);
        Assert.Equal(0, item.ReservedQuantity);
        Assert.False(item.IsLowStock);
    }

    [Fact]
    public void Reserve_Throws_InsufficientStockException_When_Stock_Is_Too_Low()
    {
        var now = DateTimeOffset.UtcNow;
        var productId = Guid.NewGuid();
        var item = InventoryItem.Create(productId, initialAvailableQuantity: 1, lowStockThreshold: 1, now);

        var ex = Assert.Throws<InsufficientStockException>(() => item.Reserve(2, now));
        Assert.Equal("STOCK_INSUFFICIENT", ex.Code);
        Assert.Equal(productId, ex.ProductId);
        Assert.Equal(2, ex.Requested);
        Assert.Equal(1, ex.Available);
    }

    [Fact]
    public void Reservation_Enforces_15_Minute_Expiry_And_Single_Resolution()
    {
        var now = new DateTimeOffset(2026, 12, 28, 12, 0, 0, TimeSpan.Zero);
        var reservation = InventoryReservation.Create(Guid.NewGuid(), Guid.NewGuid(), 1, now);

        Assert.Equal(ReservationStatus.Active, reservation.Status);
        Assert.False(reservation.IsExpiredAt(now.AddMinutes(14)));
        Assert.True(reservation.IsExpiredAt(now.AddMinutes(15)));

        reservation.Expire(now.AddMinutes(15));
        Assert.Equal(ReservationStatus.Expired, reservation.Status);

        var ex = Assert.Throws<InvalidStateTransitionException>(() => reservation.Commit(now.AddMinutes(16)));
        Assert.Equal("RESERVATION_NOT_ACTIVE", ex.Code);
    }
}
