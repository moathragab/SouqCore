namespace SouqCore.Domain.Enums;

public enum UserRole
{
    Customer = 0,
    Vendor = 1,
    Admin = 2
}

public enum VendorStatus
{
    Pending = 0,
    Approved = 1,
    Suspended = 2
}

public enum MasterOrderStatus
{
    Pending = 0,
    Reserved = 1,
    Paid = 2,
    Completed = 3,
    Cancelled = 4,
    Refunded = 5
}

public enum VendorOrderStatus
{
    Reserved = 0,
    Paid = 1,
    Processing = 2,
    Shipped = 3,
    Delivered = 4,
    Cancelled = 5,
    Refunded = 6
}

public enum RefundRequestStatus
{
    None = 0,
    PendingApproval = 1,
    Approved = 2,
    Rejected = 3
}

public enum ReservationStatus
{
    Active = 0,
    Committed = 1,
    Released = 2,
    Expired = 3
}

public enum LedgerEntryType
{
    SaleCredit = 0,
    PlatformFee = 1,
    RefundReversal = 2,
    PlatformFeeReversal = 3
}

public enum NotificationCategory
{
    Order = 0,
    Payment = 1,
    Inventory = 2,
    Governance = 3,
    Account = 4,
    Promotion = 5
}

public enum CouponDiscountType
{
    Percentage = 0,
    FixedUsd = 1
}
