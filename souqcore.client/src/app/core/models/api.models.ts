export type UserRole = 'Customer' | 'Vendor' | 'Admin';
export type VendorStatus = 'Pending' | 'Approved' | 'Suspended';
export type MasterOrderStatus = 'Pending' | 'Reserved' | 'Paid' | 'Completed' | 'Cancelled' | 'Refunded';
export type VendorOrderStatus = 'Reserved' | 'Paid' | 'Processing' | 'Shipped' | 'Delivered' | 'Cancelled' | 'Refunded';
export type RefundRequestStatus = 'None' | 'PendingApproval' | 'Approved' | 'Rejected';
export type LedgerEntryType = 'SaleCredit' | 'PlatformFee' | 'RefundReversal' | 'PlatformFeeReversal';
export type NotificationCategory = 'Order' | 'Payment' | 'Inventory' | 'Governance' | 'Account' | 'Promotion';
export type CouponDiscountType = 'Percentage' | 'FixedUsd';

export interface PublicClientConfig {
  googleClientId: string | null;
  demoAuthEnabled: boolean;
  paymobEnabled: boolean;
  paymobPublicKey: string | null;
  paymobCurrency: string;
  usdToEgpRate: number;
  stripeEnabled: boolean;
  stripePublishableKey: string | null;
  enabledPaymentProviders: string[];
  announcementEn?: string | null;
  announcementAr?: string | null;
  announcementEnabled?: boolean;
  supportEmail?: string | null;
  maintenanceModeEnabled?: boolean;
  registrationOpen?: boolean;
  reviewsEnabled?: boolean;
  promoCodesEnabled?: boolean;
}

export interface InfrastructureHealthReport {
  status: string;
  database: string;
  redis: string;
  approvedVendors: number;
  activeProducts: number;
  totalOrders: number;
}

export interface AuthUser {
  id: string;
  email: string;
  fullName: string;
  role: UserRole;
  vendorStoreId: string | null;
  vendorStatus: VendorStatus | null;
  vendorNameEn: string | null;
  vendorNameAr: string | null;
}

export interface AuthTokens {
  accessToken: string;
  refreshToken: string;
  expiresAtUtc: string;
}

export interface AuthSessionResponse {
  user: AuthUser;
  tokens: AuthTokens;
}

export interface DemoAccount {
  email: string;
  fullName: string;
  role: UserRole;
  vendorSlug: string | null;
  vendorNameEn: string | null;
  vendorNameAr: string | null;
  vendorStatus: VendorStatus | null;
}

export interface CustomerAddressDto {
  id: string;
  label: string;
  recipientName: string;
  phone: string;
  city: string;
  streetAddress: string;
  postalCode: string | null;
  isDefault: boolean;
}

export interface AccountSettingsDto {
  id: string;
  email: string;
  fullName: string;
  role: UserRole;
  phoneNumber: string | null;
  preferredLanguage: 'en' | 'ar';
  notifyOrderUpdates: boolean;
  notifyPromotions: boolean;
  hasGoogleLinked: boolean;
  hasPassword: boolean;
  createdAtUtc: string;
  addresses: CustomerAddressDto[];
}

export interface UserNotificationDto {
  id: string;
  titleEn: string;
  titleAr: string;
  messageEn: string;
  messageAr: string;
  category: NotificationCategory;
  actionUrl: string | null;
  isRead: boolean;
  createdAtUtc: string;
  readAtUtc: string | null;
}

export interface NotificationsResponseDto {
  unreadCount: number;
  items: UserNotificationDto[];
}

export interface ProductReviewDto {
  id: string;
  productId: string;
  customerId: string;
  authorName: string;
  rating: number;
  title: string;
  comment: string;
  isVerifiedPurchase: boolean;
  createdAtUtc: string;
}

export interface ProductReviewsSummaryDto {
  averageRating: number;
  reviewCount: number;
  reviews: ProductReviewDto[];
}

export interface CouponPreviewDto {
  code: string;
  discountType: CouponDiscountType;
  discountValue: number;
  discountAmountUsd: number;
  finalTotalUsd: number;
  minimumOrderAmount: number;
}

export interface VendorSummary {
  id: string;
  slug: string;
  nameEn: string;
  nameAr: string;
  descriptionEn: string;
  descriptionAr: string;
  status: VendorStatus;
  returnPolicyDays?: number;
  estimatedShippingDays?: number;
  isAcceptingOrders?: boolean;
  supportEmail?: string | null;
  supportPhone?: string | null;
  originCity?: string | null;
  logoUrl?: string | null;
}

export interface ProductSummary {
  id: string;
  vendorStoreId: string;
  vendorNameEn: string;
  vendorNameAr: string;
  sku: string;
  nameEn: string;
  nameAr: string;
  category: string;
  price: number;
  currency: string;
  imageUrl: string;
  availableQuantity: number;
  reservedQuantity: number;
  isLowStock: boolean;
  averageRating?: number;
  reviewCount?: number;
}

export interface ProductDetail {
  id: string;
  vendorStoreId: string;
  vendorSlug: string;
  vendorNameEn: string;
  vendorNameAr: string;
  sku: string;
  nameEn: string;
  nameAr: string;
  category: string;
  descriptionEn: string;
  descriptionAr: string;
  price: number;
  currency: string;
  imageUrl: string;
  availableQuantity: number;
  reservedQuantity: number;
  lowStockThreshold: number;
  isLowStock: boolean;
  averageRating?: number;
  reviewCount?: number;
  isActive?: boolean;
  returnPolicyDays?: number;
  estimatedShippingDays?: number;
  vendorAcceptingOrders?: boolean;
  vendorOriginCity?: string | null;
}

export interface PagedResult<T> {
  items: T[];
  totalCount: number;
  page: number;
  pageSize: number;
}

export interface CartItem {
  productId: string;
  sku: string;
  nameEn: string;
  nameAr: string;
  imageUrl: string;
  unitPrice: number;
  quantity: number;
  lineTotal: number;
  availableStock: number;
}

export interface VendorCartGroup {
  vendorStoreId: string;
  vendorNameEn: string;
  vendorNameAr: string;
  subtotal: number;
  items: CartItem[];
}

export interface CartDto {
  cartId: string;
  totalAmount: number;
  currency: string;
  totalItemCount: number;
  vendorGroups: VendorCartGroup[];
}

export interface OrderItemDto {
  productId: string;
  sku: string;
  nameEn: string;
  nameAr: string;
  quantity: number;
  unitPrice: number;
  lineTotal: number;
}

export interface VendorOrderDto {
  id: string;
  subOrderNumber: string;
  vendorStoreId: string;
  vendorNameEn: string;
  vendorNameAr: string;
  status: VendorOrderStatus;
  subtotalAmount: number;
  platformFeeAmount: number;
  vendorNetAmount: number;
  currency: string;
  trackingCode: string | null;
  updatedAtUtc: string;
  items: OrderItemDto[];
  refundRequestStatus?: RefundRequestStatus;
  refundReason?: string | null;
  refundReviewNote?: string | null;
  refundRequestedAtUtc?: string | null;
  refundReviewedAtUtc?: string | null;
}

export interface MasterOrderDto {
  id: string;
  orderNumber: string;
  customerId: string;
  status: MasterOrderStatus;
  totalAmount: number;
  currency: string;
  shippingCity: string;
  shippingAddress: string;
  stripePaymentIntentId: string | null;
  reservationExpiresAtUtc: string;
  createdAtUtc: string;
  paidAtUtc: string | null;
  vendorOrders: VendorOrderDto[];
  discountAmount?: number;
  couponCode?: string | null;
}

export interface CheckoutResponse {
  order: MasterOrderDto;
  clientSecret: string;
  isIdempotentReplay: boolean;
  paymentProvider: string;
  checkoutUrl: string | null;
}

export interface WebhookProcessResult {
  eventId: string;
  eventType: string;
  alreadyProcessed: boolean;
  latePaymentRefundTriggered: boolean;
}

export interface LedgerEntryDto {
  id: string;
  vendorOrderId: string;
  entryType: LedgerEntryType;
  signedAmount: number;
  currency: string;
  referenceId: string;
  createdAtUtc: string;
}

export interface VendorDashboardDto {
  store: VendorSummary;
  netBalance: number;
  grossSales: number;
  totalPlatformFees: number;
  totalRefunds: number;
  products: ProductDetail[];
  lowStockProducts: ProductSummary[];
  subOrders: VendorOrderDto[];
  ledgerEntries: LedgerEntryDto[];
  commissionRate?: number;
  pendingOrdersCount?: number;
}

export interface AdminVendorDto {
  id: string;
  slug: string;
  nameEn: string;
  nameAr: string;
  status: VendorStatus;
  commissionRate: number;
  createdAtUtc: string;
  approvedAtUtc: string | null;
  originCity?: string | null;
  isAcceptingOrders?: boolean;
}

export interface AdminUserDto {
  id: string;
  email: string;
  fullName: string;
  role: UserRole;
  isActive: boolean;
  phoneNumber: string | null;
  hasGoogleLinked: boolean;
  createdAtUtc: string;
}

export interface AdminProductDto {
  id: string;
  sku: string;
  nameEn: string;
  nameAr: string;
  category: string;
  price: number;
  availableQuantity: number;
  reservedQuantity: number;
  isActive: boolean;
  vendorNameEn: string;
  vendorNameAr: string;
  imageUrl: string;
}

export interface AdminOrderSummaryDto {
  order: MasterOrderDto;
  customerName: string;
  customerEmail: string;
}

export interface CouponDto {
  id: string;
  code: string;
  discountType: CouponDiscountType;
  discountValue: number;
  minimumOrderAmount: number;
  maxUses: number;
  timesUsed: number;
  isActive: boolean;
  expiresAtUtc: string | null;
}

export interface PlatformSettingsDto {
  defaultCommissionRate: number;
  reservationTimeoutMinutes: number;
  usdToEgpRate: number;
  supportEmail: string;
  announcementEn: string;
  announcementAr: string;
  announcementEnabled: boolean;
  maintenanceModeEnabled?: boolean;
  registrationOpen?: boolean;
  reviewsEnabled?: boolean;
  promoCodesEnabled?: boolean;
  paymobCheckoutEnabled?: boolean;
  cardSandboxEnabled?: boolean;
}

export interface TableCountDto {
  tableName: string;
  rowCount: number;
}

export interface RedisProbeResult {
  status: string;
  latencyMs: number;
  readWriteVerified: boolean;
  lockMode: string;
  details: string | null;
}

export interface DatabaseDiagnosticsSnapshot {
  status: string;
  pingLatencyMs: number;
  postgresVersion: string;
  activeReservationsCount: number;
  pendingOutboxCount: number;
  ledgerNetSum: number;
  tables: TableCountDto[];
}

export interface ApiTrafficEntry {
  timestampUtc: string;
  method: string;
  path: string;
  statusCode: number;
  elapsedMs: number;
  role: string;
}

export interface TrafficTelemetrySnapshot {
  totalRequests: number;
  success2xx: number;
  clientError4xx: number;
  serverError5xx: number;
  averageLatencyMs: number;
  recentRequests: ApiTrafficEntry[];
}

export interface HubConnectionSnapshot {
  connectionId: string;
  userId: string;
  email: string;
  role: string;
  connectedAtUtc: string;
}

export interface ControlPlaneSnapshotDto {
  server: {
    environmentName: string;
    dotNetVersion: string;
    osDescription: string;
    processId: number;
    workingSetMb: number;
    gcMemoryMb: number;
    threadCount: number;
    uptimeSeconds: number;
    serverUtc: string;
  };
  database: DatabaseDiagnosticsSnapshot;
  cache: RedisProbeResult;
  traffic: TrafficTelemetrySnapshot;
  realtime: {
    connectedCount: number;
    clients: HubConnectionSnapshot[];
  };
  switches: PlatformSettingsDto;
  integrations: {
    paymobConfigured: boolean;
    googleOAuthConfigured: boolean;
    stripeLiveConfigured: boolean;
    cloudinaryConfigured: boolean;
    demoAuthEnabled: boolean;
    hangfireEnabled: boolean;
    authRateLimitPerMin: number;
    checkoutRateLimitPerMin: number;
  };
  recentWebhooks: WebhookLogDto[];
  recentOutbox: OutboxStatusDto[];
}

export interface WebhookLogDto {
  id: string;
  provider: string;
  eventId: string;
  eventType: string;
  processedAtUtc: string;
}

export interface OutboxStatusDto {
  id: string;
  eventType: string;
  occurredAtUtc: string;
  processedAtUtc: string | null;
  retryCount: number;
}

export interface AdminDashboardDto {
  grossMerchandiseVolume: number;
  totalRefundedVolume: number;
  netMerchandiseVolume: number;
  netPlatformCommission: number;
  totalVendors: number;
  pendingVendorsCount: number;
  pendingOutboxCount: number;
  vendors: AdminVendorDto[];
  recentWebhooks: WebhookLogDto[];
  recentOutboxMessages: OutboxStatusDto[];
}

export interface ProblemDetailsError {
  status?: number;
  title?: string;
  detail?: string;
  code?: string;
  errors?: Record<string, string[]>;
}
