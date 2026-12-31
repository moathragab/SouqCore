class PublicClientConfig {
  final String? googleClientId;
  final String? googleAndroidClientId;
  final bool demoAuthEnabled;
  final bool paymobEnabled;
  final String paymobCurrency;
  final double usdToEgpRate;
  final bool stripeEnabled;
  final List<String> enabledPaymentProviders;
  final String announcementEn;
  final String announcementAr;
  final bool announcementEnabled;
  final String supportEmail;
  final bool maintenanceModeEnabled;
  final bool registrationOpen;
  final bool reviewsEnabled;
  final bool promoCodesEnabled;

  const PublicClientConfig({
    this.googleClientId,
    this.googleAndroidClientId,
    this.demoAuthEnabled = true,
    this.paymobEnabled = false,
    this.paymobCurrency = 'EGP',
    this.usdToEgpRate = 50.0,
    this.stripeEnabled = false,
    this.enabledPaymentProviders = const ['Simulation'],
    this.announcementEn = '',
    this.announcementAr = '',
    this.announcementEnabled = false,
    this.supportEmail = 'concierge@souqcore.com',
    this.maintenanceModeEnabled = false,
    this.registrationOpen = true,
    this.reviewsEnabled = true,
    this.promoCodesEnabled = true,
  });

  factory PublicClientConfig.fromJson(Map<String, dynamic> j) => PublicClientConfig(
        googleClientId: j['googleClientId']?.toString(),
        googleAndroidClientId: j['googleAndroidClientId']?.toString(),
        demoAuthEnabled: j['demoAuthEnabled'] as bool? ?? true,
        paymobEnabled: j['paymobEnabled'] as bool? ?? false,
        paymobCurrency: j['paymobCurrency']?.toString() ?? 'EGP',
        usdToEgpRate: (j['usdToEgpRate'] as num?)?.toDouble() ?? 50.0,
        stripeEnabled: j['stripeEnabled'] as bool? ?? false,
        enabledPaymentProviders: (j['enabledPaymentProviders'] as List<dynamic>?)
                ?.map((e) => e.toString())
                .toList() ??
            const ['Simulation'],
        announcementEn: j['announcementEn']?.toString() ?? '',
        announcementAr: j['announcementAr']?.toString() ?? '',
        announcementEnabled: j['announcementEnabled'] as bool? ?? false,
        supportEmail: j['supportEmail']?.toString() ?? 'concierge@souqcore.com',
        maintenanceModeEnabled: j['maintenanceModeEnabled'] as bool? ?? false,
        registrationOpen: j['registrationOpen'] as bool? ?? true,
        reviewsEnabled: j['reviewsEnabled'] as bool? ?? true,
        promoCodesEnabled: j['promoCodesEnabled'] as bool? ?? true,
      );
}

class AuthUser {
  final String id;
  final String email;
  final String fullName;
  final String role;
  final String? vendorStoreId;
  final String? vendorStatus;
  final String? vendorNameEn;
  final String? vendorNameAr;

  const AuthUser({
    required this.id,
    required this.email,
    required this.fullName,
    required this.role,
    this.vendorStoreId,
    this.vendorStatus,
    this.vendorNameEn,
    this.vendorNameAr,
  });

  AuthUser copyWith({String? fullName}) => AuthUser(
        id: id,
        email: email,
        fullName: fullName ?? this.fullName,
        role: role,
        vendorStoreId: vendorStoreId,
        vendorStatus: vendorStatus,
        vendorNameEn: vendorNameEn,
        vendorNameAr: vendorNameAr,
      );

  factory AuthUser.fromJson(Map<String, dynamic> j) => AuthUser(
        id: j['id']?.toString() ?? '',
        email: j['email']?.toString() ?? '',
        fullName: j['fullName']?.toString() ?? '',
        role: j['role']?.toString() ?? 'Customer',
        vendorStoreId: j['vendorStoreId']?.toString(),
        vendorStatus: j['vendorStatus']?.toString(),
        vendorNameEn: j['vendorNameEn']?.toString(),
        vendorNameAr: j['vendorNameAr']?.toString(),
      );
}

class AuthSession {
  final AuthUser user;
  final String accessToken;
  final String refreshToken;

  const AuthSession({
    required this.user,
    required this.accessToken,
    required this.refreshToken,
  });

  factory AuthSession.fromJson(Map<String, dynamic> j) {
    final tokens = (j['tokens'] as Map<String, dynamic>?) ?? const {};
    return AuthSession(
      user: AuthUser.fromJson((j['user'] as Map<String, dynamic>?) ?? const {}),
      accessToken: tokens['accessToken']?.toString() ?? '',
      refreshToken: tokens['refreshToken']?.toString() ?? '',
    );
  }
}

class DemoAccount {
  final String email;
  final String fullName;
  final String role;
  final String? vendorSlug;
  final String? vendorNameEn;
  final String? vendorNameAr;
  final String? vendorStatus;

  const DemoAccount({
    required this.email,
    required this.fullName,
    required this.role,
    this.vendorSlug,
    this.vendorNameEn,
    this.vendorNameAr,
    this.vendorStatus,
  });

  factory DemoAccount.fromJson(Map<String, dynamic> j) => DemoAccount(
        email: j['email']?.toString() ?? '',
        fullName: j['fullName']?.toString() ?? '',
        role: j['role']?.toString() ?? 'Customer',
        vendorSlug: j['vendorSlug']?.toString(),
        vendorNameEn: j['vendorNameEn']?.toString(),
        vendorNameAr: j['vendorNameAr']?.toString(),
        vendorStatus: j['vendorStatus']?.toString(),
      );
}

class VendorSummary {
  final String id;
  final String slug;
  final String nameEn;
  final String nameAr;
  final String descriptionEn;
  final String descriptionAr;
  final String status;
  final int returnPolicyDays;
  final int estimatedShippingDays;
  final bool isAcceptingOrders;
  final String? originCity;

  const VendorSummary({
    required this.id,
    required this.slug,
    required this.nameEn,
    required this.nameAr,
    required this.descriptionEn,
    required this.descriptionAr,
    required this.status,
    this.returnPolicyDays = 14,
    this.estimatedShippingDays = 2,
    this.isAcceptingOrders = true,
    this.originCity,
  });

  factory VendorSummary.fromJson(Map<String, dynamic> j) => VendorSummary(
        id: j['id']?.toString() ?? '',
        slug: j['slug']?.toString() ?? '',
        nameEn: j['nameEn']?.toString() ?? '',
        nameAr: j['nameAr']?.toString() ?? '',
        descriptionEn: j['descriptionEn']?.toString() ?? '',
        descriptionAr: j['descriptionAr']?.toString() ?? '',
        status: j['status']?.toString() ?? 'Approved',
        returnPolicyDays: (j['returnPolicyDays'] as num?)?.toInt() ?? 14,
        estimatedShippingDays: (j['estimatedShippingDays'] as num?)?.toInt() ?? 2,
        isAcceptingOrders: j['isAcceptingOrders'] as bool? ?? true,
        originCity: j['originCity']?.toString(),
      );
}

class ProductSummary {
  final String id;
  final String vendorStoreId;
  final String vendorNameEn;
  final String vendorNameAr;
  final String sku;
  final String nameEn;
  final String nameAr;
  final String category;
  final double price;
  final String currency;
  final String imageUrl;
  final int availableQuantity;
  final int reservedQuantity;
  final bool isLowStock;
  final double averageRating;
  final int reviewCount;

  const ProductSummary({
    required this.id,
    required this.vendorStoreId,
    required this.vendorNameEn,
    required this.vendorNameAr,
    required this.sku,
    required this.nameEn,
    required this.nameAr,
    required this.category,
    required this.price,
    required this.currency,
    required this.imageUrl,
    required this.availableQuantity,
    required this.reservedQuantity,
    required this.isLowStock,
    this.averageRating = 0,
    this.reviewCount = 0,
  });

  factory ProductSummary.fromJson(Map<String, dynamic> j) => ProductSummary(
        id: j['id']?.toString() ?? '',
        vendorStoreId: j['vendorStoreId']?.toString() ?? '',
        vendorNameEn: j['vendorNameEn']?.toString() ?? '',
        vendorNameAr: j['vendorNameAr']?.toString() ?? '',
        sku: j['sku']?.toString() ?? '',
        nameEn: j['nameEn']?.toString() ?? '',
        nameAr: j['nameAr']?.toString() ?? '',
        category: j['category']?.toString() ?? '',
        price: (j['price'] as num?)?.toDouble() ?? 0,
        currency: j['currency']?.toString() ?? 'USD',
        imageUrl: j['imageUrl']?.toString() ?? '',
        availableQuantity: (j['availableQuantity'] as num?)?.toInt() ?? 0,
        reservedQuantity: (j['reservedQuantity'] as num?)?.toInt() ?? 0,
        isLowStock: j['isLowStock'] as bool? ?? false,
        averageRating: (j['averageRating'] as num?)?.toDouble() ?? 0,
        reviewCount: (j['reviewCount'] as num?)?.toInt() ?? 0,
      );
}

class ProductDetail {
  final String id;
  final String vendorStoreId;
  final String vendorSlug;
  final String vendorNameEn;
  final String vendorNameAr;
  final String sku;
  final String nameEn;
  final String nameAr;
  final String category;
  final String descriptionEn;
  final String descriptionAr;
  final double price;
  final String currency;
  final String imageUrl;
  final int availableQuantity;
  final int reservedQuantity;
  final int lowStockThreshold;
  final bool isLowStock;
  final double averageRating;
  final int reviewCount;
  final bool isActive;
  final int returnPolicyDays;
  final int estimatedShippingDays;
  final bool vendorAcceptingOrders;

  const ProductDetail({
    required this.id,
    required this.vendorStoreId,
    required this.vendorSlug,
    required this.vendorNameEn,
    required this.vendorNameAr,
    required this.sku,
    required this.nameEn,
    required this.nameAr,
    required this.category,
    required this.descriptionEn,
    required this.descriptionAr,
    required this.price,
    required this.currency,
    required this.imageUrl,
    required this.availableQuantity,
    required this.reservedQuantity,
    required this.lowStockThreshold,
    required this.isLowStock,
    this.averageRating = 0,
    this.reviewCount = 0,
    this.isActive = true,
    this.returnPolicyDays = 14,
    this.estimatedShippingDays = 2,
    this.vendorAcceptingOrders = true,
  });

  factory ProductDetail.fromJson(Map<String, dynamic> j) => ProductDetail(
        id: j['id']?.toString() ?? '',
        vendorStoreId: j['vendorStoreId']?.toString() ?? '',
        vendorSlug: j['vendorSlug']?.toString() ?? '',
        vendorNameEn: j['vendorNameEn']?.toString() ?? '',
        vendorNameAr: j['vendorNameAr']?.toString() ?? '',
        sku: j['sku']?.toString() ?? '',
        nameEn: j['nameEn']?.toString() ?? '',
        nameAr: j['nameAr']?.toString() ?? '',
        category: j['category']?.toString() ?? '',
        descriptionEn: j['descriptionEn']?.toString() ?? '',
        descriptionAr: j['descriptionAr']?.toString() ?? '',
        price: (j['price'] as num?)?.toDouble() ?? 0,
        currency: j['currency']?.toString() ?? 'USD',
        imageUrl: j['imageUrl']?.toString() ?? '',
        availableQuantity: (j['availableQuantity'] as num?)?.toInt() ?? 0,
        reservedQuantity: (j['reservedQuantity'] as num?)?.toInt() ?? 0,
        lowStockThreshold: (j['lowStockThreshold'] as num?)?.toInt() ?? 0,
        isLowStock: j['isLowStock'] as bool? ?? false,
        averageRating: (j['averageRating'] as num?)?.toDouble() ?? 0,
        reviewCount: (j['reviewCount'] as num?)?.toInt() ?? 0,
        isActive: j['isActive'] as bool? ?? true,
        returnPolicyDays: (j['returnPolicyDays'] as num?)?.toInt() ?? 14,
        estimatedShippingDays: (j['estimatedShippingDays'] as num?)?.toInt() ?? 2,
        vendorAcceptingOrders: j['vendorAcceptingOrders'] as bool? ?? true,
      );
}

class ProductReviewDto {
  final String id;
  final String authorName;
  final int rating;
  final String title;
  final String comment;
  final bool isVerifiedPurchase;
  final DateTime? createdAtUtc;

  const ProductReviewDto({
    required this.id,
    required this.authorName,
    required this.rating,
    required this.title,
    required this.comment,
    required this.isVerifiedPurchase,
    this.createdAtUtc,
  });

  factory ProductReviewDto.fromJson(Map<String, dynamic> j) => ProductReviewDto(
        id: j['id']?.toString() ?? '',
        authorName: j['authorName']?.toString() ?? '',
        rating: (j['rating'] as num?)?.toInt() ?? 5,
        title: j['title']?.toString() ?? '',
        comment: j['comment']?.toString() ?? '',
        isVerifiedPurchase: j['isVerifiedPurchase'] as bool? ?? false,
        createdAtUtc: DateTime.tryParse(j['createdAtUtc']?.toString() ?? ''),
      );
}

class ProductReviewsSummary {
  final double averageRating;
  final int reviewCount;
  final List<ProductReviewDto> reviews;

  const ProductReviewsSummary({
    required this.averageRating,
    required this.reviewCount,
    required this.reviews,
  });

  factory ProductReviewsSummary.fromJson(Map<String, dynamic> j) => ProductReviewsSummary(
        averageRating: (j['averageRating'] as num?)?.toDouble() ?? 0,
        reviewCount: (j['reviewCount'] as num?)?.toInt() ?? 0,
        reviews: (j['reviews'] as List<dynamic>?)
                ?.map((e) => ProductReviewDto.fromJson(e as Map<String, dynamic>))
                .toList() ??
            const [],
      );
}

class CartItemDto {
  final String productId;
  final String sku;
  final String nameEn;
  final String nameAr;
  final String imageUrl;
  final double unitPrice;
  final int quantity;
  final double lineTotal;
  final int availableStock;

  const CartItemDto({
    required this.productId,
    required this.sku,
    required this.nameEn,
    required this.nameAr,
    required this.imageUrl,
    required this.unitPrice,
    required this.quantity,
    required this.lineTotal,
    required this.availableStock,
  });

  factory CartItemDto.fromJson(Map<String, dynamic> j) => CartItemDto(
        productId: j['productId']?.toString() ?? '',
        sku: j['sku']?.toString() ?? '',
        nameEn: j['nameEn']?.toString() ?? '',
        nameAr: j['nameAr']?.toString() ?? '',
        imageUrl: j['imageUrl']?.toString() ?? '',
        unitPrice: (j['unitPrice'] as num?)?.toDouble() ?? 0,
        quantity: (j['quantity'] as num?)?.toInt() ?? 1,
        lineTotal: (j['lineTotal'] as num?)?.toDouble() ?? 0,
        availableStock: (j['availableStock'] as num?)?.toInt() ?? 0,
      );
}

class VendorCartGroup {
  final String vendorStoreId;
  final String vendorNameEn;
  final String vendorNameAr;
  final double subtotal;
  final List<CartItemDto> items;

  const VendorCartGroup({
    required this.vendorStoreId,
    required this.vendorNameEn,
    required this.vendorNameAr,
    required this.subtotal,
    required this.items,
  });

  factory VendorCartGroup.fromJson(Map<String, dynamic> j) => VendorCartGroup(
        vendorStoreId: j['vendorStoreId']?.toString() ?? '',
        vendorNameEn: j['vendorNameEn']?.toString() ?? '',
        vendorNameAr: j['vendorNameAr']?.toString() ?? '',
        subtotal: (j['subtotal'] as num?)?.toDouble() ?? 0,
        items: (j['items'] as List<dynamic>?)
                ?.map((e) => CartItemDto.fromJson(e as Map<String, dynamic>))
                .toList() ??
            const [],
      );
}

class CartDto {
  final String cartId;
  final double totalAmount;
  final String currency;
  final int totalItemCount;
  final List<VendorCartGroup> vendorGroups;

  const CartDto({
    required this.cartId,
    required this.totalAmount,
    required this.currency,
    required this.totalItemCount,
    required this.vendorGroups,
  });

  factory CartDto.empty() => const CartDto(
        cartId: '',
        totalAmount: 0,
        currency: 'USD',
        totalItemCount: 0,
        vendorGroups: [],
      );

  factory CartDto.fromJson(Map<String, dynamic> j) => CartDto(
        cartId: j['cartId']?.toString() ?? '',
        totalAmount: (j['totalAmount'] as num?)?.toDouble() ?? 0,
        currency: j['currency']?.toString() ?? 'USD',
        totalItemCount: (j['totalItemCount'] as num?)?.toInt() ?? 0,
        vendorGroups: (j['vendorGroups'] as List<dynamic>?)
                ?.map((e) => VendorCartGroup.fromJson(e as Map<String, dynamic>))
                .toList() ??
            const [],
      );
}

class OrderItemDto {
  final String productId;
  final String sku;
  final String nameEn;
  final String nameAr;
  final int quantity;
  final double unitPrice;
  final double lineTotal;

  const OrderItemDto({
    required this.productId,
    required this.sku,
    required this.nameEn,
    required this.nameAr,
    required this.quantity,
    required this.unitPrice,
    required this.lineTotal,
  });

  factory OrderItemDto.fromJson(Map<String, dynamic> j) => OrderItemDto(
        productId: j['productId']?.toString() ?? '',
        sku: j['sku']?.toString() ?? '',
        nameEn: j['nameEn']?.toString() ?? '',
        nameAr: j['nameAr']?.toString() ?? '',
        quantity: (j['quantity'] as num?)?.toInt() ?? 1,
        unitPrice: (j['unitPrice'] as num?)?.toDouble() ?? 0,
        lineTotal: (j['lineTotal'] as num?)?.toDouble() ?? 0,
      );
}

class VendorOrderDto {
  final String id;
  final String subOrderNumber;
  final String vendorStoreId;
  final String vendorNameEn;
  final String vendorNameAr;
  final String status;
  final double subtotalAmount;
  final double platformFeeAmount;
  final double vendorNetAmount;
  final String? trackingCode;
  final DateTime? updatedAtUtc;
  final List<OrderItemDto> items;
  final String refundRequestStatus;
  final String? refundReason;
  final String? refundReviewNote;
  final DateTime? refundRequestedAtUtc;
  final DateTime? refundReviewedAtUtc;

  const VendorOrderDto({
    required this.id,
    required this.subOrderNumber,
    required this.vendorStoreId,
    required this.vendorNameEn,
    required this.vendorNameAr,
    required this.status,
    required this.subtotalAmount,
    required this.platformFeeAmount,
    required this.vendorNetAmount,
    this.trackingCode,
    this.updatedAtUtc,
    this.items = const [],
    this.refundRequestStatus = 'None',
    this.refundReason,
    this.refundReviewNote,
    this.refundRequestedAtUtc,
    this.refundReviewedAtUtc,
  });

  factory VendorOrderDto.fromJson(Map<String, dynamic> j) => VendorOrderDto(
        id: j['id']?.toString() ?? '',
        subOrderNumber: j['subOrderNumber']?.toString() ?? '',
        vendorStoreId: j['vendorStoreId']?.toString() ?? '',
        vendorNameEn: j['vendorNameEn']?.toString() ?? '',
        vendorNameAr: j['vendorNameAr']?.toString() ?? '',
        status: j['status']?.toString() ?? 'Reserved',
        subtotalAmount: (j['subtotalAmount'] as num?)?.toDouble() ?? 0,
        platformFeeAmount: (j['platformFeeAmount'] as num?)?.toDouble() ?? 0,
        vendorNetAmount: (j['vendorNetAmount'] as num?)?.toDouble() ?? 0,
        trackingCode: j['trackingCode']?.toString(),
        updatedAtUtc: DateTime.tryParse(j['updatedAtUtc']?.toString() ?? ''),
        items: (j['items'] as List<dynamic>?)
                ?.map((e) => OrderItemDto.fromJson(e as Map<String, dynamic>))
                .toList() ??
            const [],
        refundRequestStatus: j['refundRequestStatus']?.toString() ?? 'None',
        refundReason: j['refundReason']?.toString(),
        refundReviewNote: j['refundReviewNote']?.toString(),
        refundRequestedAtUtc: DateTime.tryParse(j['refundRequestedAtUtc']?.toString() ?? ''),
        refundReviewedAtUtc: DateTime.tryParse(j['refundReviewedAtUtc']?.toString() ?? ''),
      );
}

class MasterOrderDto {
  final String id;
  final String orderNumber;
  final String status;
  final double totalAmount;
  final double discountAmount;
  final String? couponCode;
  final String shippingCity;
  final String shippingAddress;
  final String? stripePaymentIntentId;
  final DateTime? reservationExpiresAtUtc;
  final DateTime? createdAtUtc;
  final List<VendorOrderDto> vendorOrders;

  const MasterOrderDto({
    required this.id,
    required this.orderNumber,
    required this.status,
    required this.totalAmount,
    this.discountAmount = 0,
    this.couponCode,
    required this.shippingCity,
    required this.shippingAddress,
    this.stripePaymentIntentId,
    this.reservationExpiresAtUtc,
    this.createdAtUtc,
    this.vendorOrders = const [],
  });

  factory MasterOrderDto.fromJson(Map<String, dynamic> j) => MasterOrderDto(
        id: j['id']?.toString() ?? '',
        orderNumber: j['orderNumber']?.toString() ?? '',
        status: j['status']?.toString() ?? 'Reserved',
        totalAmount: (j['totalAmount'] as num?)?.toDouble() ?? 0,
        discountAmount: (j['discountAmount'] as num?)?.toDouble() ?? 0,
        couponCode: j['couponCode']?.toString(),
        shippingCity: j['shippingCity']?.toString() ?? '',
        shippingAddress: j['shippingAddress']?.toString() ?? '',
        stripePaymentIntentId: j['stripePaymentIntentId']?.toString(),
        reservationExpiresAtUtc: DateTime.tryParse(j['reservationExpiresAtUtc']?.toString() ?? ''),
        createdAtUtc: DateTime.tryParse(j['createdAtUtc']?.toString() ?? ''),
        vendorOrders: (j['vendorOrders'] as List<dynamic>?)
                ?.map((e) => VendorOrderDto.fromJson(e as Map<String, dynamic>))
                .toList() ??
            const [],
      );
}

class CheckoutResponse {
  final MasterOrderDto order;
  final String paymentProvider;
  final String? checkoutUrl;

  const CheckoutResponse({
    required this.order,
    required this.paymentProvider,
    this.checkoutUrl,
  });

  factory CheckoutResponse.fromJson(Map<String, dynamic> j) => CheckoutResponse(
        order: MasterOrderDto.fromJson((j['order'] as Map<String, dynamic>?) ?? const {}),
        paymentProvider: j['paymentProvider']?.toString() ?? 'Simulation',
        checkoutUrl: j['checkoutUrl']?.toString(),
      );
}

class CouponPreview {
  final String code;
  final double discountAmountUsd;
  final double finalTotalUsd;

  const CouponPreview({
    required this.code,
    required this.discountAmountUsd,
    required this.finalTotalUsd,
  });

  factory CouponPreview.fromJson(Map<String, dynamic> j) => CouponPreview(
        code: j['code']?.toString() ?? '',
        discountAmountUsd: (j['discountAmountUsd'] as num?)?.toDouble() ?? 0,
        finalTotalUsd: (j['finalTotalUsd'] as num?)?.toDouble() ?? 0,
      );
}

class CustomerAddress {
  final String id;
  final String label;
  final String recipientName;
  final String phone;
  final String city;
  final String streetAddress;
  final String? postalCode;
  final bool isDefault;

  const CustomerAddress({
    required this.id,
    required this.label,
    required this.recipientName,
    required this.phone,
    required this.city,
    required this.streetAddress,
    this.postalCode,
    required this.isDefault,
  });

  factory CustomerAddress.fromJson(Map<String, dynamic> j) => CustomerAddress(
        id: j['id']?.toString() ?? '',
        label: j['label']?.toString() ?? '',
        recipientName: j['recipientName']?.toString() ?? '',
        phone: j['phone']?.toString() ?? '',
        city: j['city']?.toString() ?? '',
        streetAddress: j['streetAddress']?.toString() ?? '',
        postalCode: j['postalCode']?.toString(),
        isDefault: j['isDefault'] as bool? ?? false,
      );
}

class AccountSettings {
  final String email;
  final String fullName;
  final String role;
  final String? phoneNumber;
  final String preferredLanguage;
  final bool notifyOrderUpdates;
  final bool notifyPromotions;
  final bool hasGoogleLinked;
  final bool hasPassword;
  final List<CustomerAddress> addresses;

  const AccountSettings({
    required this.email,
    required this.fullName,
    required this.role,
    this.phoneNumber,
    this.preferredLanguage = 'en',
    this.notifyOrderUpdates = true,
    this.notifyPromotions = false,
    this.hasGoogleLinked = false,
    this.hasPassword = true,
    this.addresses = const [],
  });

  factory AccountSettings.fromJson(Map<String, dynamic> j) => AccountSettings(
        email: j['email']?.toString() ?? '',
        fullName: j['fullName']?.toString() ?? '',
        role: j['role']?.toString() ?? 'Customer',
        phoneNumber: j['phoneNumber']?.toString(),
        preferredLanguage: j['preferredLanguage']?.toString() ?? 'en',
        notifyOrderUpdates: j['notifyOrderUpdates'] as bool? ?? true,
        notifyPromotions: j['notifyPromotions'] as bool? ?? false,
        hasGoogleLinked: j['hasGoogleLinked'] as bool? ?? false,
        hasPassword: j['hasPassword'] as bool? ?? true,
        addresses: (j['addresses'] as List<dynamic>?)
                ?.map((e) => CustomerAddress.fromJson(e as Map<String, dynamic>))
                .toList() ??
            const [],
      );
}

class UserNotification {
  final String id;
  final String titleEn;
  final String titleAr;
  final String messageEn;
  final String messageAr;
  final String category;
  final bool isRead;
  final DateTime? createdAtUtc;

  const UserNotification({
    required this.id,
    required this.titleEn,
    required this.titleAr,
    required this.messageEn,
    required this.messageAr,
    required this.category,
    required this.isRead,
    this.createdAtUtc,
  });

  factory UserNotification.fromJson(Map<String, dynamic> j) => UserNotification(
        id: j['id']?.toString() ?? '',
        titleEn: j['titleEn']?.toString() ?? '',
        titleAr: j['titleAr']?.toString() ?? '',
        messageEn: j['messageEn']?.toString() ?? '',
        messageAr: j['messageAr']?.toString() ?? '',
        category: j['category']?.toString() ?? 'Order',
        isRead: j['isRead'] as bool? ?? false,
        createdAtUtc: DateTime.tryParse(j['createdAtUtc']?.toString() ?? ''),
      );
}

class VendorDashboard {
  final VendorSummary store;
  final double netBalance;
  final double grossSales;
  final double totalPlatformFees;
  final int pendingOrdersCount;
  final List<ProductDetail> products;
  final List<ProductSummary> lowStockProducts;
  final List<VendorOrderDto> subOrders;

  const VendorDashboard({
    required this.store,
    required this.netBalance,
    required this.grossSales,
    required this.totalPlatformFees,
    required this.pendingOrdersCount,
    required this.products,
    required this.lowStockProducts,
    required this.subOrders,
  });

  factory VendorDashboard.fromJson(Map<String, dynamic> j) => VendorDashboard(
        store: VendorSummary.fromJson((j['store'] as Map<String, dynamic>?) ?? const {}),
        netBalance: (j['netBalance'] as num?)?.toDouble() ?? 0,
        grossSales: (j['grossSales'] as num?)?.toDouble() ?? 0,
        totalPlatformFees: (j['totalPlatformFees'] as num?)?.toDouble() ?? 0,
        pendingOrdersCount: (j['pendingOrdersCount'] as num?)?.toInt() ?? 0,
        products: (j['products'] as List<dynamic>?)
                ?.map((e) => ProductDetail.fromJson(e as Map<String, dynamic>))
                .toList() ??
            const [],
        lowStockProducts: (j['lowStockProducts'] as List<dynamic>?)
                ?.map((e) => ProductSummary.fromJson(e as Map<String, dynamic>))
                .toList() ??
            const [],
        subOrders: (j['subOrders'] as List<dynamic>?)
                ?.map((e) => VendorOrderDto.fromJson(e as Map<String, dynamic>))
                .toList() ??
            const [],
      );
}

class AdminVendorDto {
  final String id;
  final String slug;
  final String nameEn;
  final String nameAr;
  final String status;
  final double commissionRate;

  const AdminVendorDto({
    required this.id,
    required this.slug,
    required this.nameEn,
    required this.nameAr,
    required this.status,
    required this.commissionRate,
  });

  factory AdminVendorDto.fromJson(Map<String, dynamic> j) => AdminVendorDto(
        id: j['id']?.toString() ?? '',
        slug: j['slug']?.toString() ?? '',
        nameEn: j['nameEn']?.toString() ?? '',
        nameAr: j['nameAr']?.toString() ?? '',
        status: j['status']?.toString() ?? 'Pending',
        commissionRate: (j['commissionRate'] as num?)?.toDouble() ?? 0.1,
      );
}

class AdminDashboard {
  final double gmv;
  final double netVolume;
  final double netCommission;
  final int pendingVendorsCount;
  final List<AdminVendorDto> vendors;

  const AdminDashboard({
    required this.gmv,
    required this.netVolume,
    required this.netCommission,
    required this.pendingVendorsCount,
    required this.vendors,
  });

  factory AdminDashboard.fromJson(Map<String, dynamic> j) => AdminDashboard(
        gmv: (j['grossMerchandiseVolume'] as num?)?.toDouble() ?? 0,
        netVolume: (j['netMerchandiseVolume'] as num?)?.toDouble() ?? 0,
        netCommission: (j['netPlatformCommission'] as num?)?.toDouble() ?? 0,
        pendingVendorsCount: (j['pendingVendorsCount'] as num?)?.toInt() ?? 0,
        vendors: (j['vendors'] as List<dynamic>?)
                ?.map((e) => AdminVendorDto.fromJson(e as Map<String, dynamic>))
                .toList() ??
            const [],
      );
}
