using SouqCore.Domain.Enums;

namespace SouqCore.Domain.Events;

public sealed record OrderReservedDomainEvent(
    Guid MasterOrderId,
    string OrderNumber,
    DateTimeOffset ExpiresAtUtc,
    DateTimeOffset OccurredAtUtc) : IDomainEvent;

public sealed record OrderPaidDomainEvent(
    Guid MasterOrderId,
    string OrderNumber,
    decimal TotalAmount,
    string Currency,
    DateTimeOffset OccurredAtUtc) : IDomainEvent;

public sealed record VendorOrderStatusChangedDomainEvent(
    Guid VendorOrderId,
    Guid MasterOrderId,
    Guid VendorStoreId,
    string SubOrderNumber,
    VendorOrderStatus PreviousStatus,
    VendorOrderStatus NewStatus,
    DateTimeOffset OccurredAtUtc) : IDomainEvent;

public sealed record VendorOrderRefundedDomainEvent(
    Guid VendorOrderId,
    Guid MasterOrderId,
    Guid VendorStoreId,
    decimal RefundAmount,
    string Currency,
    DateTimeOffset OccurredAtUtc) : IDomainEvent;

public sealed record VendorOrderRefundRequestedDomainEvent(
    Guid VendorOrderId,
    Guid MasterOrderId,
    Guid VendorStoreId,
    string SubOrderNumber,
    string? Reason,
    DateTimeOffset OccurredAtUtc) : IDomainEvent;

public sealed record LowStockDomainEvent(
    Guid ProductId,
    Guid VendorStoreId,
    string Sku,
    int AvailableQuantity,
    int LowStockThreshold,
    DateTimeOffset OccurredAtUtc) : IDomainEvent;
