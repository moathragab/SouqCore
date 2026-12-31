using Microsoft.AspNetCore.SignalR;
using SouqCore.Application.Abstractions;
using SouqCore.Domain.Enums;

namespace SouqCore.Server.Realtime;

/// <summary>
/// Broadcasts order lifecycle and low-stock events to authenticated Customer, Vendor, and Admin SignalR groups.
/// </summary>
internal sealed class SignalRRealtimeNotifier(
    IHubContext<SouqCoreHub> hubContext,
    IClock clock) : IRealtimeNotifier
{
    public async Task NotifyMasterOrderUpdatedAsync(
        Guid customerId,
        Guid masterOrderId,
        string orderNumber,
        MasterOrderStatus status,
        CancellationToken ct)
    {
        var payload = new
        {
            masterOrderId,
            orderNumber,
            status = status.ToString(),
            updatedAtUtc = clock.UtcNow
        };

        await hubContext.Clients
            .Groups([SouqCoreHub.CustomerGroup(customerId), SouqCoreHub.AdminGroup])
            .SendAsync("MasterOrderUpdated", payload, ct);
    }

    public async Task NotifyVendorOrderUpdatedAsync(
        Guid customerId,
        Guid vendorStoreId,
        Guid vendorOrderId,
        string subOrderNumber,
        VendorOrderStatus status,
        CancellationToken ct)
    {
        var payload = new
        {
            vendorStoreId,
            vendorOrderId,
            subOrderNumber,
            status = status.ToString(),
            updatedAtUtc = clock.UtcNow
        };

        await hubContext.Clients
            .Groups([
                SouqCoreHub.CustomerGroup(customerId),
                SouqCoreHub.VendorGroup(vendorStoreId),
                SouqCoreHub.AdminGroup
            ])
            .SendAsync("VendorOrderUpdated", payload, ct);
    }

    public async Task NotifyLowStockAsync(
        Guid vendorStoreId,
        Guid productId,
        string sku,
        int availableQuantity,
        CancellationToken ct)
    {
        var payload = new
        {
            vendorStoreId,
            productId,
            sku,
            availableQuantity,
            detectedAtUtc = clock.UtcNow
        };

        await hubContext.Clients
            .Groups([SouqCoreHub.VendorGroup(vendorStoreId), SouqCoreHub.AdminGroup])
            .SendAsync("LowStockAlert", payload, ct);
    }

    public async Task NotifyUserNotificationAsync(
        Guid userId,
        Guid notificationId,
        string titleEn,
        string titleAr,
        CancellationToken ct)
    {
        var payload = new
        {
            notificationId,
            titleEn,
            titleAr,
            createdAtUtc = clock.UtcNow
        };

        await hubContext.Clients
            .Group(SouqCoreHub.UserGroup(userId))
            .SendAsync("NotificationReceived", payload, ct);
    }

    public async Task NotifyPublicConfigUpdatedAsync(string source, CancellationToken ct)
    {
        var payload = new
        {
            source,
            updatedAtUtc = clock.UtcNow
        };

        await hubContext.Clients
            .Group(SouqCoreHub.PublicGroup)
            .SendAsync("PublicConfigUpdated", payload, ct);
    }

    public async Task NotifyCatalogUpdatedAsync(string scope, Guid? entityId, CancellationToken ct)
    {
        var payload = new
        {
            scope,
            entityId,
            updatedAtUtc = clock.UtcNow
        };

        await hubContext.Clients
            .Group(SouqCoreHub.PublicGroup)
            .SendAsync("CatalogUpdated", payload, ct);
    }

    public async Task NotifyProductReviewsUpdatedAsync(Guid productId, CancellationToken ct)
    {
        var payload = new
        {
            productId,
            updatedAtUtc = clock.UtcNow
        };

        await hubContext.Clients
            .Group(SouqCoreHub.PublicGroup)
            .SendAsync("ProductReviewsUpdated", payload, ct);
    }

    public async Task NotifySystemAnnouncementAsync(
        string titleEn,
        string titleAr,
        string messageEn,
        string messageAr,
        string severity,
        CancellationToken ct)
    {
        var payload = new
        {
            titleEn,
            titleAr,
            messageEn,
            messageAr,
            severity,
            createdAtUtc = clock.UtcNow
        };

        await hubContext.Clients
            .Group(SouqCoreHub.PublicGroup)
            .SendAsync("SystemAnnouncement", payload, ct);
    }
}
