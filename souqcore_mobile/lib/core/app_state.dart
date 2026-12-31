import 'dart:async';
import 'package:material_ui/material_ui.dart';
import 'package:shared_preferences/shared_preferences.dart';
import 'api_client.dart';
import 'google_auth.dart';
import 'i18n.dart';
import 'models.dart';
import 'realtime_client.dart';

class LiveToastMessage {
  final String message;
  final String tone; // 'info' | 'success' | 'warning'
  final int nonce;

  const LiveToastMessage({
    required this.message,
    this.tone = 'info',
    required this.nonce,
  });
}

class SouqAppState extends ChangeNotifier {
  static const _langPrefKey = 'souqcore_lang';
  static const _apiUrlPrefKey = 'souqcore_api_base_url';

  final SouqCoreApiClient api;
  final bool ownsApi;
  final bool enableRealtime;
  late final SouqCoreRealtimeClient? _realtime;

  PublicClientConfig config = const PublicClientConfig();
  AuthUser? user;
  CartDto cart = CartDto.empty();
  Set<String> wishlistIds = <String>{};
  List<UserNotification> notifications = const [];
  List<ProductSummary> recentlyViewed = const [];
  int unreadNotifications = 0;

  bool isArabic = false;
  bool isBootstrapping = true;
  bool isRealtimeConnected = false;
  int activeTabIndex = 0;

  int orderRefreshNonce = 0;
  int vendorRefreshNonce = 0;
  int adminRefreshNonce = 0;
  int catalogRefreshNonce = 0;
  int reviewRefreshNonce = 0;
  int _toastSeq = 0;
  LiveToastMessage? pendingLiveToast;
  String? liveBannerMessage;

  final VoidCallback? _externalOnAuthExpired;

  SouqAppState({
    SouqCoreApiClient? apiClient,
    this.ownsApi = true,
    this.enableRealtime = true,
    VoidCallback? onAuthExpired,
  })  : _externalOnAuthExpired = onAuthExpired,
        api = apiClient ?? SouqCoreApiClient() {
    api.onAuthExpired = _handleAuthExpired;
    api.onTokensRefreshed = _handleTokensRefreshed;
    if (enableRealtime) {
      _realtime = SouqCoreRealtimeClient(
        baseUrlProvider: () => api.baseUrl,
        accessTokenProvider: () => api.accessToken,
        onEvent: _handleRealtimeEvent,
        onConnectionChanged: (connected) {
          isRealtimeConnected = connected;
          if (connected) {
            unawaited(refreshPublicConfig());
          }
          notifyListeners();
        },
      );
    } else {
      _realtime = null;
    }
  }

  void _handleTokensRefreshed() {
    if (_realtime == null) return;
    _realtime.stop();
    _realtime.start();
  }

  void _handleAuthExpired() {
    _realtime?.stop();
    user = null;
    cart = CartDto.empty();
    wishlistIds = <String>{};
    notifications = const [];
    unreadNotifications = 0;
    isRealtimeConnected = false;
    _realtime?.start();
    notifyListeners();
    _externalOnAuthExpired?.call();
  }

  void consumeLiveToast() {
    pendingLiveToast = null;
  }

  void _pushLiveToast(String message, {String tone = 'info'}) {
    if (message.trim().isEmpty) return;
    pendingLiveToast = LiveToastMessage(
      message: message,
      tone: tone,
      nonce: ++_toastSeq,
    );
  }

  void bumpOrderRefresh() {
    orderRefreshNonce += 1;
    notifyListeners();
  }

  SouqI18n get t => SouqI18n(isArabic);
  bool get isAuthenticated => user != null;
  bool get isCustomer => user?.role == 'Customer';
  bool get isVendor => user?.role == 'Vendor';
  bool get isAdmin => user?.role == 'Admin';

  Future<void> bootstrap() async {
    isBootstrapping = true;
    notifyListeners();

    try {
      try {
        final prefs = await SharedPreferences.getInstance();
        isArabic = prefs.getString(_langPrefKey) == 'ar';
        final savedUrl = prefs.getString(_apiUrlPrefKey);
        if (savedUrl != null && savedUrl.trim().isNotEmpty) {
          final isLocalDevUrl = savedUrl.contains('localhost') ||
              savedUrl.contains('127.0.0.1') ||
              savedUrl.contains('10.0.2.2');
          if (!SouqCoreApiClient.hasCompiledApiUrl || !isLocalDevUrl) {
            api.setBaseUrlOverride(savedUrl);
          }
        }
      } catch (_) {}

      try {
        await api.ensureBaseUrlResolved();
        config = await api.fetchPublicConfig();
        if (Uri.base.queryParameters.containsKey('hmac')) {
          await api.confirmPaymob(Uri.base.queryParameters);
        }
      } catch (_) {}

      await api.loadStoredTokens();
      if (api.hasTokens) {
        try {
          final loadedUser = await api.fetchMe();
          if (loadedUser.role != 'Customer') {
            await api.clearTokens();
            user = null;
          } else {
            user = loadedUser;
            await _afterSignIn();
          }
        } catch (_) {
          await api.clearTokens();
          user = null;
        }
      }
      if (!_realtimeStarted()) {
        _realtime?.start();
      }
    } finally {
      isBootstrapping = false;
      notifyListeners();
    }
  }

  bool _realtimeStarted() => isAuthenticated && isCustomer;

  Future<void> updateServerBaseUrl(String rawUrl) async {
    final trimmed = rawUrl.trim();
    api.setBaseUrlOverride(trimmed.isEmpty ? null : trimmed);
    try {
      final prefs = await SharedPreferences.getInstance();
      if (trimmed.isEmpty) {
        await prefs.remove(_apiUrlPrefKey);
      } else {
        await prefs.setString(_apiUrlPrefKey, trimmed);
      }
    } catch (_) {}
    await bootstrap();
  }

  Future<void> setLanguage(bool arabic) async {
    if (isArabic == arabic) return;
    isArabic = arabic;
    notifyListeners();
    try {
      final prefs = await SharedPreferences.getInstance();
      await prefs.setString(_langPrefKey, arabic ? 'ar' : 'en');
    } catch (_) {}
  }

  void switchTab(int index) {
    if (activeTabIndex == index) return;
    activeTabIndex = index;
    notifyListeners();
  }

  void clearLiveBanner() {
    if (liveBannerMessage == null) return;
    liveBannerMessage = null;
    notifyListeners();
  }

  Future<void> applyAuthSession(AuthSession session) async {
    if (session.user.role != 'Customer') {
      await api.logout();
      user = null;
      notifyListeners();
      throw const ApiException(
        403,
        'SouqCore Mobile is exclusively for shoppers (Customer accounts). Please use the web platform for Vendor or Admin access.',
        code: 'MOBILE_CUSTOMER_ONLY',
      );
    }
    user = session.user;
    activeTabIndex = 0;
    notifyListeners();
    await _afterSignIn();
    notifyListeners();
  }

  Future<void> _afterSignIn() async {
    if (user == null) return;
    _realtime?.stop();
    _realtime?.start();

    final futures = <Future<void>>[refreshNotifications()];
    if (isCustomer) {
      futures.add(refreshCart());
      futures.add(refreshWishlist());
    }
    await Future.wait(futures);
  }

  Future<void> refreshPublicConfig({bool announceChanges = false}) async {
    try {
      final prev = config;
      final next = await api.fetchPublicConfig();
      config = next;
      if (announceChanges) {
        if (next.maintenanceModeEnabled != prev.maintenanceModeEnabled) {
          _pushLiveToast(
            next.maintenanceModeEnabled
                ? t.pick(
                    'Maintenance mode active — ordering is paused.',
                    'تم تفعيل وضع الصيانة — الطلبات متوقفة مؤقتاً.',
                  )
                : t.pick(
                    'Maintenance mode ended — store is live.',
                    'تم إنهاء وضع الصيانة — المتجر متاح الآن.',
                  ),
            tone: next.maintenanceModeEnabled ? 'warning' : 'success',
          );
        } else if (next.registrationOpen != prev.registrationOpen) {
          _pushLiveToast(
            next.registrationOpen
                ? t.pick('New registrations are open again.', 'تم إعادة فتح تسجيل الحسابات الجديدة.')
                : t.pick('New registrations are temporarily paused.', 'تم إيقاف تسجيل الحسابات الجديدة مؤقتاً.'),
            tone: next.registrationOpen ? 'info' : 'warning',
          );
        } else if (next.paymobEnabled != prev.paymobEnabled ||
            next.reviewsEnabled != prev.reviewsEnabled ||
            next.promoCodesEnabled != prev.promoCodesEnabled ||
            next.enabledPaymentProviders.join(',') != prev.enabledPaymentProviders.join(',')) {
          _pushLiveToast(
            t.pick('Store settings updated live.', 'تم تحديث إعدادات المنصة فوراً.'),
            tone: 'info',
          );
        }
      }
      notifyListeners();
    } catch (_) {}
  }

  Future<void> refreshCart() async {
    if (!isCustomer) {
      cart = CartDto.empty();
      notifyListeners();
      return;
    }
    try {
      cart = await api.fetchCart();
      notifyListeners();
    } catch (_) {}
  }

  int cartQuantityFor(String productId) {
    for (final group in cart.vendorGroups) {
      for (final item in group.items) {
        if (item.productId == productId) return item.quantity;
      }
    }
    return 0;
  }

  void recordRecentlyViewed(ProductSummary item) {
    final next = <ProductSummary>[
      item,
      ...recentlyViewed.where((x) => x.id != item.id),
    ];
    recentlyViewed = next.take(8).toList();
    notifyListeners();
  }

  Future<void> addToCart(String productId, {int quantity = 1}) async {
    cart = await api.addToCart(productId: productId, quantity: quantity);
    notifyListeners();
  }

  Future<void> updateCartQuantity(String productId, int quantity) async {
    cart = await api.updateCartItem(productId: productId, quantity: quantity);
    notifyListeners();
  }

  Future<void> clearCart() async {
    await api.clearCart();
    cart = CartDto.empty();
    notifyListeners();
  }

  Future<void> refreshWishlist() async {
    if (!isCustomer) {
      wishlistIds = <String>{};
      notifyListeners();
      return;
    }
    try {
      final items = await api.fetchWishlist();
      wishlistIds = items.map((e) => e.id).toSet();
      notifyListeners();
    } catch (_) {}
  }

  Future<bool> toggleWishlist(String productId) async {
    final added = await api.toggleWishlist(productId);
    final next = Set<String>.from(wishlistIds);
    if (added) {
      next.add(productId);
    } else {
      next.remove(productId);
    }
    wishlistIds = next;
    notifyListeners();
    return added;
  }

  Future<void> refreshNotifications() async {
    if (!isAuthenticated) {
      notifications = const [];
      unreadNotifications = 0;
      notifyListeners();
      return;
    }
    try {
      final page = await api.fetchNotifications();
      notifications = page.items;
      unreadNotifications = page.unreadCount;
      notifyListeners();
    } catch (_) {}
  }

  Future<void> markNotificationRead(String id) async {
    await api.markNotificationRead(id);
    notifications = notifications
        .map(
          (n) => n.id == id
              ? UserNotification(
                  id: n.id,
                  titleEn: n.titleEn,
                  titleAr: n.titleAr,
                  messageEn: n.messageEn,
                  messageAr: n.messageAr,
                  category: n.category,
                  isRead: true,
                  createdAtUtc: n.createdAtUtc,
                )
              : n,
        )
        .toList();
    unreadNotifications = notifications.where((n) => !n.isRead).length;
    notifyListeners();
  }

  Future<void> markAllNotificationsRead() async {
    await api.markAllNotificationsRead();
    notifications = notifications
        .map(
          (n) => UserNotification(
            id: n.id,
            titleEn: n.titleEn,
            titleAr: n.titleAr,
            messageEn: n.messageEn,
            messageAr: n.messageAr,
            category: n.category,
            isRead: true,
            createdAtUtc: n.createdAtUtc,
          ),
        )
        .toList();
    unreadNotifications = 0;
    notifyListeners();
  }

  void updateUserName(String fullName) {
    if (user == null) return;
    user = user!.copyWith(fullName: fullName);
    notifyListeners();
  }

  Future<void> signOut() async {
    _realtime?.stop();
    await api.logout();
    await GoogleAuthService.signOutQuietly();
    user = null;
    cart = CartDto.empty();
    wishlistIds = <String>{};
    notifications = const [];
    unreadNotifications = 0;
    isRealtimeConnected = false;
    activeTabIndex = 0;
    liveBannerMessage = null;
    _realtime?.start();
    notifyListeners();
  }

  void _handleRealtimeEvent(String target, List<dynamic> args) {
    final payload = args.isNotEmpty && args.first is Map ? args.first as Map : const {};
    switch (target) {
      case 'MasterOrderUpdated':
        orderRefreshNonce += 1;
        vendorRefreshNonce += 1;
        adminRefreshNonce += 1;
        final msg = t.pick(
          'Live update: Order status changed.',
          'تحديث مباشر: تم تحديث حالة الطلب.',
        );
        liveBannerMessage = msg;
        _pushLiveToast(msg, tone: 'success');
        notifyListeners();
      case 'VendorOrderUpdated':
        orderRefreshNonce += 1;
        vendorRefreshNonce += 1;
        final msg = t.pick(
          'Live update: Fulfillment status updated.',
          'تحديث مباشر: تم تحديث حالة التجهيز والشحن.',
        );
        liveBannerMessage = msg;
        _pushLiveToast(msg, tone: 'info');
        notifyListeners();
      case 'LowStockAlert':
        vendorRefreshNonce += 1;
        catalogRefreshNonce += 1;
        liveBannerMessage = t.pick(
          'Low stock alert received from warehouse.',
          'تنبيه انخفاض مخزون من المستودع.',
        );
        notifyListeners();
      case 'NotificationReceived':
        final titleEn = payload['titleEn']?.toString() ?? '';
        final titleAr = payload['titleAr']?.toString() ?? '';
        final label = t.pick(titleEn, titleAr);
        if (label.trim().isNotEmpty) {
          _pushLiveToast(label, tone: 'info');
          notifyListeners();
        }
        unawaited(refreshNotifications());
      case 'PublicConfigUpdated':
        unawaited(refreshPublicConfig(announceChanges: true));
      case 'CatalogUpdated':
        catalogRefreshNonce += 1;
        notifyListeners();
      case 'ProductReviewsUpdated':
        reviewRefreshNonce += 1;
        notifyListeners();
      case 'SystemAnnouncement':
        if (!isAuthenticated) {
          final titleEn = payload['titleEn']?.toString() ?? 'System Notice';
          final titleAr = payload['titleAr']?.toString() ?? titleEn;
          final msgEn = payload['messageEn']?.toString() ?? '';
          final msgAr = payload['messageAr']?.toString() ?? msgEn;
          final headline = t.pick(titleEn, titleAr);
          final body = t.pick(msgEn, msgAr);
          final combined = body.isNotEmpty ? '$headline · $body' : headline;
          liveBannerMessage = combined;
          _pushLiveToast(combined, tone: 'info');
          notifyListeners();
        }
    }
  }

  @override
  void dispose() {
    _realtime?.dispose();
    if (ownsApi) {
      api.dispose();
    }
    super.dispose();
  }
}
