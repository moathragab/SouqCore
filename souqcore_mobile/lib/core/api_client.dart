import 'dart:async';
import 'dart:convert';
import 'package:flutter/foundation.dart';
import 'package:http/http.dart' as http;
import 'models.dart';
import 'token_storage.dart';

class ApiException implements Exception {
  final int statusCode;
  final String code;
  final String message;

  const ApiException(
    this.statusCode,
    this.message, {
    this.code = '',
  });

  @override
  String toString() => message;
}

class PaymobConfirmResult {
  final String eventId;
  final String eventType;
  final bool alreadyProcessed;
  final bool latePaymentRefundTriggered;

  const PaymobConfirmResult({
    required this.eventId,
    required this.eventType,
    required this.alreadyProcessed,
    this.latePaymentRefundTriggered = false,
  });

  bool get succeeded => eventType.contains('succeeded') && !latePaymentRefundTriggered;

  factory PaymobConfirmResult.fromJson(Map<String, dynamic> j) => PaymobConfirmResult(
        eventId: j['eventId']?.toString() ?? '',
        eventType: j['eventType']?.toString() ?? '',
        alreadyProcessed: j['alreadyProcessed'] as bool? ?? false,
        latePaymentRefundTriggered: j['latePaymentRefundTriggered'] as bool? ?? false,
      );
}

class PagedProducts {
  final List<ProductSummary> items;
  final int totalCount;
  final int page;
  final int pageSize;

  const PagedProducts({
    required this.items,
    required this.totalCount,
    required this.page,
    required this.pageSize,
  });
}

class NotificationsPage {
  final int unreadCount;
  final List<UserNotification> items;

  const NotificationsPage({
    required this.unreadCount,
    required this.items,
  });
}

class SouqCoreApiClient {
  static const _envBaseUrl = String.fromEnvironment('SOUQCORE_API_URL');
  static bool get hasCompiledApiUrl => _envBaseUrl.isNotEmpty;

  final http.Client _http;
  final TokenStorage _tokenStorage;
  VoidCallback? onAuthExpired;
  VoidCallback? onTokensRefreshed;

  String _baseUrl;
  bool _resolvedBaseUrl;
  String? _accessToken;
  String? _refreshToken;
  Future<bool>? _refreshInFlight;

  SouqCoreApiClient({
    http.Client? httpClient,
    TokenStorage? tokenStorage,
    String? baseUrl,
    this.onAuthExpired,
  })  : _http = httpClient ?? http.Client(),
        _tokenStorage = tokenStorage ?? PlatformTokenStorage(),
        _baseUrl = _normalizeBase(
          baseUrl ?? (_envBaseUrl.isNotEmpty ? _envBaseUrl : _defaultBaseUrl()),
        ),
        _resolvedBaseUrl = baseUrl != null || _envBaseUrl.isNotEmpty;

  String get baseUrl => _baseUrl;
  String? get accessToken => _accessToken;
  bool get hasTokens => _accessToken != null && _accessToken!.isNotEmpty;

  static String _normalizeBase(String url) =>
      url.endsWith('/') ? url.substring(0, url.length - 1) : url;

  static String _defaultBaseUrl() {
    if (kIsWeb) {
      final host = Uri.base.host;
      if (host == 'localhost' || host == '127.0.0.1' || host.isEmpty) {
        return 'http://localhost:5265';
      }
      return Uri.base.origin;
    }
    if (defaultTargetPlatform == TargetPlatform.android) {
      return 'http://10.0.2.2:5265';
    }
    return 'http://localhost:5265';
  }

  List<String> _probeCandidates() {
    if (kIsWeb) {
      return const ['http://localhost:5265', 'http://localhost:5261'];
    }
    if (defaultTargetPlatform == TargetPlatform.android) {
      return const [
        'http://10.0.2.2:5265',
        'http://10.0.2.2:5261',
        'http://localhost:5265',
        'http://localhost:5261',
      ];
    }
    return const ['http://localhost:5265', 'http://localhost:5261'];
  }

  void setBaseUrlOverride(String? url) {
    final trimmed = url?.trim() ?? '';
    if (trimmed.isEmpty) {
      _baseUrl = _normalizeBase(
        _envBaseUrl.isNotEmpty ? _envBaseUrl : _defaultBaseUrl(),
      );
      _resolvedBaseUrl = _envBaseUrl.isNotEmpty;
      return;
    }
    _baseUrl = _normalizeBase(trimmed);
    _resolvedBaseUrl = true;
  }

  Future<void> ensureBaseUrlResolved() async {
    if (_resolvedBaseUrl) return;
    final candidates = _probeCandidates();
    final hits = await Future.wait(
      candidates.map((candidate) async {
        try {
          final res = await _http
              .get(Uri.parse('$candidate/api/v1/config/public'))
              .timeout(const Duration(seconds: 2));
          if (res.statusCode >= 200 && res.statusCode < 300) {
            return candidate;
          }
        } catch (_) {}
        return null;
      }),
    );
    final firstValid = hits.whereType<String>().firstOrNull;
    if (firstValid != null) {
      _baseUrl = firstValid;
      _resolvedBaseUrl = true;
    }
  }

  Future<bool> testConnection(String candidateUrl) async {
    final normalized = _normalizeBase(candidateUrl.trim());
    if (normalized.isEmpty) return false;
    try {
      final res = await _http
          .get(Uri.parse('$normalized/api/v1/config/public'))
          .timeout(const Duration(seconds: 3));
      return res.statusCode >= 200 && res.statusCode < 500;
    } catch (_) {
      return false;
    }
  }

  String resolveImageUrl(String raw) {
    final trimmed = raw.trim();
    if (trimmed.isEmpty) return '';
    if (trimmed.startsWith('http://') || trimmed.startsWith('https://')) {
      return trimmed;
    }
    if (trimmed.startsWith('/')) {
      return '$_baseUrl$trimmed';
    }
    return '$_baseUrl/$trimmed';
  }

  Future<void> loadStoredTokens() async {
    _accessToken = await _tokenStorage.readAccessToken();
    _refreshToken = await _tokenStorage.readRefreshToken();
  }

  Future<void> setTokens(String accessToken, String refreshToken) async {
    _accessToken = accessToken;
    _refreshToken = refreshToken;
    await _tokenStorage.saveTokens(accessToken, refreshToken);
  }

  Future<void> clearTokens() async {
    _accessToken = null;
    _refreshToken = null;
    await _tokenStorage.clearTokens();
  }

  Future<dynamic> _request(
    String method,
    String path, {
    Object? body,
    bool auth = true,
    bool retried = false,
  }) async {
    await ensureBaseUrlResolved();
    final uri = Uri.parse('$_baseUrl$path');
    final headers = <String, String>{
      'Accept': 'application/json',
      if (body != null) 'Content-Type': 'application/json',
      if (auth && _accessToken != null && _accessToken!.isNotEmpty)
        'Authorization': 'Bearer $_accessToken',
    };

    final encodedBody = body == null ? null : jsonEncode(body);
    late http.Response res;
    try {
      switch (method) {
        case 'GET':
          res = await _http.get(uri, headers: headers).timeout(const Duration(seconds: 15));
        case 'POST':
          res = await _http
              .post(uri, headers: headers, body: encodedBody)
              .timeout(const Duration(seconds: 15));
        case 'PUT':
          res = await _http
              .put(uri, headers: headers, body: encodedBody)
              .timeout(const Duration(seconds: 15));
        case 'PATCH':
          res = await _http
              .patch(uri, headers: headers, body: encodedBody)
              .timeout(const Duration(seconds: 15));
        case 'DELETE':
          res = await _http
              .delete(uri, headers: headers, body: encodedBody)
              .timeout(const Duration(seconds: 15));
        default:
          throw UnsupportedError('Unsupported HTTP method: $method');
      }
    } on TimeoutException {
      throw const ApiException(408, 'Request timed out. Check backend connection.', code: 'NETWORK_TIMEOUT');
    } catch (_) {
      throw const ApiException(0, 'Network connection failed.', code: 'NETWORK_ERROR');
    }

    if (res.statusCode == 401 && auth && !retried && _refreshToken != null && _refreshToken!.isNotEmpty) {
      final refreshed = await _tryRefresh();
      if (refreshed) {
        return _request(method, path, body: body, auth: auth, retried: true);
      }
      await clearTokens();
      onAuthExpired?.call();
      throw const ApiException(401, 'Session expired. Please sign in again.', code: 'SESSION_EXPIRED');
    }

    if (res.statusCode >= 400) {
      throw _parseError(res);
    }

    if (res.statusCode == 204 || res.body.trim().isEmpty) {
      return null;
    }

    return jsonDecode(res.body);
  }

  Future<bool> _tryRefresh() {
    final existing = _refreshInFlight;
    if (existing != null) return existing;

    final future = () async {
      try {
        final rt = _refreshToken;
        if (rt == null || rt.isEmpty) return false;
        final uri = Uri.parse('$_baseUrl/api/v1/auth/refresh');
        final res = await _http
            .post(
              uri,
              headers: const {
                'Accept': 'application/json',
                'Content-Type': 'application/json',
              },
              body: jsonEncode({'refreshToken': rt}),
            )
            .timeout(const Duration(seconds: 10));
        if (res.statusCode >= 200 && res.statusCode < 300 && res.body.isNotEmpty) {
          final session = AuthSession.fromJson(jsonDecode(res.body) as Map<String, dynamic>);
          if (session.accessToken.isNotEmpty) {
            await setTokens(session.accessToken, session.refreshToken);
            onTokensRefreshed?.call();
            return true;
          }
        }
        return false;
      } catch (_) {
        return false;
      } finally {
        _refreshInFlight = null;
      }
    }();

    _refreshInFlight = future;
    return future;
  }

  ApiException _parseError(http.Response res) {
    try {
      final raw = jsonDecode(res.body);
      if (raw is Map<String, dynamic>) {
        final detail = raw['detail']?.toString();
        final title = raw['title']?.toString();
        final error = raw['error']?.toString();
        final extensions = raw['extensions'];
        String code = raw['code']?.toString() ?? '';
        if (code.isEmpty && extensions is Map<String, dynamic>) {
          code = extensions['code']?.toString() ?? '';
        }
        String? firstValidationMsg;
        final errorsMap = raw['errors'];
        if (errorsMap is Map<String, dynamic>) {
          for (final v in errorsMap.values) {
            if (v is List && v.isNotEmpty && v.first.toString().trim().isNotEmpty) {
              firstValidationMsg = v.first.toString().trim();
              break;
            }
          }
        }
        final msg = (firstValidationMsg != null && firstValidationMsg.isNotEmpty)
            ? firstValidationMsg
            : (detail != null && detail.isNotEmpty)
                ? detail
                : (title != null && title.isNotEmpty)
                    ? title
                    : (error ?? 'Request failed (${res.statusCode})');
        return ApiException(res.statusCode, msg, code: code);
      }
    } catch (_) {}
    return ApiException(res.statusCode, 'Request failed (${res.statusCode})');
  }

  // ---- Config & Health ----
  Future<PublicClientConfig> fetchPublicConfig() async {
    final data = await _request('GET', '/api/v1/config/public', auth: false);
    return PublicClientConfig.fromJson(data as Map<String, dynamic>);
  }

  Future<Map<String, dynamic>> fetchHealth() async {
    final data = await _request('GET', '/api/health', auth: false);
    return (data as Map<String, dynamic>?) ?? const {};
  }

  // ---- Auth ----
  Future<AuthSession> _saveSession(dynamic data) async {
    final session = AuthSession.fromJson(data as Map<String, dynamic>);
    await setTokens(session.accessToken, session.refreshToken);
    return session;
  }

  Future<AuthSession> login(String email, String password) async {
    final data = await _request(
      'POST',
      '/api/v1/auth/login',
      auth: false,
      body: {'email': email, 'password': password},
    );
    return _saveSession(data);
  }

  Future<AuthSession> registerCustomer({
    required String email,
    required String fullName,
    required String password,
  }) async {
    final data = await _request(
      'POST',
      '/api/v1/auth/register/customer',
      auth: false,
      body: {'email': email, 'fullName': fullName, 'password': password},
    );
    return _saveSession(data);
  }

  Future<AuthSession> registerVendor({
    required String email,
    required String fullName,
    required String password,
    required String storeSlug,
    required String storeNameEn,
    required String storeNameAr,
    required String descriptionEn,
    required String descriptionAr,
  }) async {
    final data = await _request(
      'POST',
      '/api/v1/auth/register/vendor',
      auth: false,
      body: {
        'email': email,
        'fullName': fullName,
        'password': password,
        'storeSlug': storeSlug,
        'storeNameEn': storeNameEn,
        'storeNameAr': storeNameAr,
        'descriptionEn': descriptionEn,
        'descriptionAr': descriptionAr,
      },
    );
    return _saveSession(data);
  }

  Future<AuthSession> loginWithGoogle(String idToken) async {
    final data = await _request(
      'POST',
      '/api/v1/auth/google',
      auth: false,
      body: {'idToken': idToken},
    );
    return _saveSession(data);
  }

  Future<List<DemoAccount>> fetchDemoAccounts() async {
    final data = await _request('GET', '/api/v1/auth/demo-accounts', auth: false);
    final list = data as List<dynamic>? ?? const [];
    return list.map((e) => DemoAccount.fromJson(e as Map<String, dynamic>)).toList();
  }

  Future<AuthSession> demoLogin({required String role, String? email}) async {
    final data = await _request(
      'POST',
      '/api/v1/auth/demo-login',
      auth: false,
      body: {'role': role, 'email': ?email},
    );
    return _saveSession(data);
  }

  Future<AuthUser> fetchMe() async {
    final data = await _request('GET', '/api/v1/auth/me');
    return AuthUser.fromJson(data as Map<String, dynamic>);
  }

  Future<void> logout() async {
    final rt = _refreshToken;
    try {
      if (rt != null && rt.isNotEmpty) {
        await _request('POST', '/api/v1/auth/logout', body: {'refreshToken': rt});
      }
    } catch (_) {
    } finally {
      await clearTokens();
    }
  }

  // ---- Catalog & Reviews & Coupons ----
  Future<List<VendorSummary>> fetchVendors() async {
    final data = await _request('GET', '/api/v1/catalog/vendors', auth: false);
    final list = data as List<dynamic>? ?? const [];
    return list.map((e) => VendorSummary.fromJson(e as Map<String, dynamic>)).toList();
  }

  Future<PagedProducts> fetchProducts({
    String? searchText,
    String? category,
    String? vendorStoreId,
    double? minPrice,
    double? maxPrice,
    bool inStockOnly = false,
    String sortBy = 'featured',
    int page = 1,
    int pageSize = 24,
  }) async {
    final params = <String, String>{
      'page': '$page',
      'pageSize': '$pageSize',
      'sortBy': sortBy,
      if (searchText != null && searchText.trim().isNotEmpty) 'searchText': searchText.trim(),
      if (category != null && category.trim().isNotEmpty) 'category': category.trim(),
      if (vendorStoreId != null && vendorStoreId.trim().isNotEmpty) 'vendorStoreId': vendorStoreId.trim(),
      if (minPrice != null) 'minPrice': minPrice.toStringAsFixed(0),
      if (maxPrice != null) 'maxPrice': maxPrice.toStringAsFixed(0),
      if (inStockOnly) 'inStockOnly': 'true',
    };
    final query = Uri(queryParameters: params).query;
    final data = await _request('GET', '/api/v1/catalog/products?$query', auth: false);
    final map = data as Map<String, dynamic>;
    final items = (map['items'] as List<dynamic>? ?? const [])
        .map((e) => ProductSummary.fromJson(e as Map<String, dynamic>))
        .toList();
    return PagedProducts(
      items: items,
      totalCount: (map['totalCount'] as num?)?.toInt() ?? items.length,
      page: (map['page'] as num?)?.toInt() ?? page,
      pageSize: (map['pageSize'] as num?)?.toInt() ?? pageSize,
    );
  }

  Future<ProductDetail> fetchProductDetail(String productId) async {
    final data = await _request('GET', '/api/v1/catalog/products/$productId', auth: false);
    return ProductDetail.fromJson(data as Map<String, dynamic>);
  }

  Future<ProductReviewsSummary> fetchReviews(String productId) async {
    final data = await _request('GET', '/api/v1/catalog/products/$productId/reviews', auth: false);
    return ProductReviewsSummary.fromJson(data as Map<String, dynamic>);
  }

  Future<ProductReviewsSummary> submitReview({
    required String productId,
    required int rating,
    required String title,
    required String comment,
  }) async {
    final data = await _request(
      'POST',
      '/api/v1/catalog/products/$productId/reviews',
      body: {'rating': rating, 'title': title, 'comment': comment},
    );
    return ProductReviewsSummary.fromJson(data as Map<String, dynamic>);
  }

  Future<CouponPreview> validateCoupon({
    required String code,
    required double subtotalUsd,
  }) async {
    final query = Uri(queryParameters: {
      'code': code.trim(),
      'subtotalUsd': subtotalUsd.toStringAsFixed(2),
    }).query;
    final data = await _request('GET', '/api/v1/catalog/coupons/validate?$query', auth: false);
    return CouponPreview.fromJson(data as Map<String, dynamic>);
  }

  // ---- Cart ----
  Future<CartDto> fetchCart() async {
    final data = await _request('GET', '/api/v1/cart');
    return CartDto.fromJson(data as Map<String, dynamic>);
  }

  Future<CartDto> addToCart({required String productId, int quantity = 1}) async {
    final data = await _request(
      'POST',
      '/api/v1/cart/items',
      body: {'productId': productId, 'quantity': quantity},
    );
    return CartDto.fromJson(data as Map<String, dynamic>);
  }

  Future<CartDto> updateCartItem({required String productId, required int quantity}) async {
    final data = await _request(
      'PUT',
      '/api/v1/cart/items/$productId',
      body: {'quantity': quantity},
    );
    return CartDto.fromJson(data as Map<String, dynamic>);
  }

  Future<void> clearCart() async {
    await _request('DELETE', '/api/v1/cart');
  }

  // ---- Orders ----
  Future<CheckoutResponse> checkout({
    required String shippingCity,
    required String shippingAddress,
    required String idempotencyKey,
    required String paymentProvider,
    String? returnUrl,
    String? couponCode,
  }) async {
    final data = await _request(
      'POST',
      '/api/v1/orders/checkout',
      body: {
        'shippingCity': shippingCity,
        'shippingAddress': shippingAddress,
        'idempotencyKey': idempotencyKey,
        'paymentProvider': paymentProvider,
        if (returnUrl != null && returnUrl.isNotEmpty) 'returnUrl': returnUrl,
        if (couponCode != null && couponCode.trim().isNotEmpty) 'couponCode': couponCode.trim(),
      },
    );
    return CheckoutResponse.fromJson(data as Map<String, dynamic>);
  }

  Future<void> simulatePayment({required String masterOrderId, bool succeeded = true}) async {
    await _request(
      'POST',
      '/api/v1/orders/$masterOrderId/simulate-payment',
      body: {'succeeded': succeeded},
    );
  }

  Future<PaymobConfirmResult> confirmPaymob(Map<String, String> queryParams) async {
    final data = await _request('POST', '/api/v1/orders/paymob/confirm', body: queryParams);
    if (data is Map<String, dynamic>) {
      return PaymobConfirmResult.fromJson(data);
    }
    return const PaymobConfirmResult(eventId: '', eventType: '', alreadyProcessed: false);
  }

  Future<List<MasterOrderDto>> fetchMyOrders() async {
    final data = await _request('GET', '/api/v1/orders/my');
    final list = data as List<dynamic>? ?? const [];
    return list.map((e) => MasterOrderDto.fromJson(e as Map<String, dynamic>)).toList();
  }

  Future<MasterOrderDto> cancelOrder(String masterOrderId) async {
    final data = await _request('POST', '/api/v1/orders/$masterOrderId/cancel');
    return MasterOrderDto.fromJson(data as Map<String, dynamic>);
  }

  Future<MasterOrderDto> refundVendorOrder(String vendorOrderId, {String? reason}) async {
    final trimmed = reason?.trim();
    final data = await _request(
      'POST',
      '/api/v1/orders/vendor-orders/$vendorOrderId/refund',
      body: {
        'reason': (trimmed != null && trimmed.isNotEmpty) ? trimmed : null,
      },
    );
    return MasterOrderDto.fromJson(data as Map<String, dynamic>);
  }

  // ---- Account, Notifications & Wishlist ----
  Future<AccountSettings> fetchAccountSettings() async {
    final data = await _request('GET', '/api/v1/account/settings');
    return AccountSettings.fromJson(data as Map<String, dynamic>);
  }

  Future<AccountSettings> updateAccountSettings({
    required String fullName,
    String? phoneNumber,
    required String preferredLanguage,
    required bool notifyOrderUpdates,
    required bool notifyPromotions,
  }) async {
    final data = await _request(
      'PUT',
      '/api/v1/account/settings',
      body: {
        'fullName': fullName,
        'phoneNumber': phoneNumber,
        'preferredLanguage': preferredLanguage,
        'notifyOrderUpdates': notifyOrderUpdates,
        'notifyPromotions': notifyPromotions,
      },
    );
    return AccountSettings.fromJson(data as Map<String, dynamic>);
  }

  Future<void> changePassword({
    required String currentPassword,
    required String newPassword,
  }) async {
    await _request(
      'POST',
      '/api/v1/account/change-password',
      body: {'currentPassword': currentPassword, 'newPassword': newPassword},
    );
  }

  Future<List<CustomerAddress>> saveAddress({
    String? id,
    required String label,
    required String recipientName,
    required String phone,
    required String city,
    required String streetAddress,
    String? postalCode,
    required bool isDefault,
  }) async {
    final body = {
      'label': label,
      'recipientName': recipientName,
      'phone': phone,
      'city': city,
      'streetAddress': streetAddress,
      'postalCode': postalCode,
      'isDefault': isDefault,
    };
    final data = id == null
        ? await _request('POST', '/api/v1/account/addresses', body: body)
        : await _request('PUT', '/api/v1/account/addresses/$id', body: body);
    final list = data as List<dynamic>? ?? const [];
    return list.map((e) => CustomerAddress.fromJson(e as Map<String, dynamic>)).toList();
  }

  Future<List<CustomerAddress>> deleteAddress(String id) async {
    final data = await _request('DELETE', '/api/v1/account/addresses/$id');
    final list = data as List<dynamic>? ?? const [];
    return list.map((e) => CustomerAddress.fromJson(e as Map<String, dynamic>)).toList();
  }

  Future<NotificationsPage> fetchNotifications() async {
    final data = await _request('GET', '/api/v1/notifications');
    final map = data as Map<String, dynamic>;
    final items = (map['items'] as List<dynamic>? ?? const [])
        .map((e) => UserNotification.fromJson(e as Map<String, dynamic>))
        .toList();
    return NotificationsPage(
      unreadCount: (map['unreadCount'] as num?)?.toInt() ?? items.where((x) => !x.isRead).length,
      items: items,
    );
  }

  Future<void> markNotificationRead(String id) async {
    await _request('PATCH', '/api/v1/notifications/$id/read');
  }

  Future<void> markAllNotificationsRead() async {
    await _request('POST', '/api/v1/notifications/read-all');
  }

  Future<List<ProductSummary>> fetchWishlist() async {
    final data = await _request('GET', '/api/v1/wishlist');
    final list = data as List<dynamic>? ?? const [];
    return list.map((e) => ProductSummary.fromJson(e as Map<String, dynamic>)).toList();
  }

  Future<bool> toggleWishlist(String productId) async {
    final data = await _request('POST', '/api/v1/wishlist/$productId/toggle');
    final map = data as Map<String, dynamic>;
    return map['isWishlisted'] as bool? ?? false;
  }

  // ---- Vendor Studio ----
  Future<VendorDashboard> fetchVendorDashboard() async {
    final data = await _request('GET', '/api/v1/vendor/dashboard');
    return VendorDashboard.fromJson(data as Map<String, dynamic>);
  }

  Future<ProductDetail> updateVendorStock({
    required String productId,
    double? newPrice,
    int? newAvailableStock,
  }) async {
    final data = await _request(
      'PATCH',
      '/api/v1/vendor/products/$productId/stock',
      body: {
        'newPrice': ?newPrice,
        'newAvailableStock': ?newAvailableStock,
      },
    );
    return ProductDetail.fromJson(data as Map<String, dynamic>);
  }

  Future<VendorOrderDto> updateVendorOrderStatus({
    required String vendorOrderId,
    required String targetStatus,
    String? trackingCode,
  }) async {
    final data = await _request(
      'PATCH',
      '/api/v1/vendor/orders/$vendorOrderId/status',
      body: {
        'targetStatus': targetStatus,
        if (trackingCode != null && trackingCode.trim().isNotEmpty) 'trackingCode': trackingCode.trim(),
      },
    );
    return VendorOrderDto.fromJson(data as Map<String, dynamic>);
  }

  Future<VendorSummary> updateVendorSettings({
    required String nameEn,
    required String nameAr,
    required String descriptionEn,
    required String descriptionAr,
    String? supportEmail,
    String? supportPhone,
    String? originCity,
    String? logoUrl,
    required int returnPolicyDays,
    required int estimatedShippingDays,
    required bool isAcceptingOrders,
  }) async {
    final data = await _request(
      'PUT',
      '/api/v1/vendor/settings',
      body: {
        'nameEn': nameEn,
        'nameAr': nameAr,
        'descriptionEn': descriptionEn,
        'descriptionAr': descriptionAr,
        'supportEmail': supportEmail,
        'supportPhone': supportPhone,
        'originCity': originCity,
        'logoUrl': logoUrl,
        'returnPolicyDays': returnPolicyDays,
        'estimatedShippingDays': estimatedShippingDays,
        'isAcceptingOrders': isAcceptingOrders,
      },
    );
    return VendorSummary.fromJson(data as Map<String, dynamic>);
  }

  // ---- Admin ----
  Future<AdminDashboard> fetchAdminDashboard() async {
    final data = await _request('GET', '/api/v1/admin/dashboard');
    return AdminDashboard.fromJson(data as Map<String, dynamic>);
  }

  Future<AdminVendorDto> reviewVendor({
    required String vendorId,
    required bool approve,
    double? commissionRate,
    String? note,
  }) async {
    final data = await _request(
      'PATCH',
      '/api/v1/admin/vendors/$vendorId/review',
      body: {
        'approve': approve,
        'commissionRate': ?commissionRate,
        if (note != null && note.isNotEmpty) 'note': note,
      },
    );
    return AdminVendorDto.fromJson(data as Map<String, dynamic>);
  }

  Future<int> releaseExpiredReservations() async {
    final data = await _request('POST', '/api/v1/admin/jobs/release-expired-reservations');
    final map = data as Map<String, dynamic>? ?? const {};
    return (map['releasedCount'] as num?)?.toInt() ?? 0;
  }

  void dispose() {
    _http.close();
  }
}
