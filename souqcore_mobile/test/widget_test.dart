import 'dart:convert';
import 'package:flutter/widgets.dart'
    show
        AxisDirection,
        Builder,
        MediaQuery,
        MediaQueryData,
        Scrollable,
        SizedBox,
        Widget;
import 'package:flutter_test/flutter_test.dart';
import 'package:http/http.dart' as http;
import 'package:http/testing.dart';
import 'package:material_ui/material_ui.dart' show MaterialApp, Size;
import 'package:shared_preferences/shared_preferences.dart';
import 'package:souqcore_mobile/core/api_client.dart';
import 'package:souqcore_mobile/core/app_state.dart';
import 'package:souqcore_mobile/core/i18n.dart';
import 'package:souqcore_mobile/core/models.dart' show AuthUser, VendorOrderDto;
import 'package:souqcore_mobile/core/paymob_webview.dart';
import 'package:souqcore_mobile/core/token_storage.dart';
import 'package:souqcore_mobile/main.dart';
import 'package:souqcore_mobile/screens/paymob_checkout_screen.dart';

MockClient _createMockHttp() {
  return MockClient((request) async {
    final path = request.url.path;

    if (path == '/api/v1/config/public') {
      return http.Response(
        jsonEncode({
          'googleAndroidClientId': '1078408892686-hfarvnv01j9t64rkrslhi7sseddsdnhi.apps.googleusercontent.com',
          'demoAuthEnabled': true,
          'paymobEnabled': true,
          'paymobCurrency': 'EGP',
          'usdToEgpRate': 50.0,
          'enabledPaymentProviders': ['Simulation', 'Paymob'],
          'announcementEnabled': true,
          'announcementEn': 'Spring studio curation live.',
          'announcementAr': 'تشكيلة الربيع متاحة الآن.',
          'registrationOpen': true,
          'reviewsEnabled': true,
          'promoCodesEnabled': true,
        }),
        200,
        headers: {'content-type': 'application/json'},
      );
    }

    if (path == '/api/v1/auth/demo-accounts') {
      return http.Response(
        jsonEncode([
          {
            'email': 'customer@souqcore.test',
            'fullName': 'Demo Customer',
            'role': 'Customer',
          },
          {
            'email': 'vendor@souqcore.test',
            'fullName': 'Demo Vendor',
            'role': 'Vendor',
            'vendorNameEn': 'Nile Acoustics',
          },
          {
            'email': 'admin@souqcore.test',
            'fullName': 'Demo Admin',
            'role': 'Admin',
          },
        ]),
        200,
        headers: {'content-type': 'application/json'},
      );
    }

    if (path == '/api/v1/catalog/vendors') {
      return http.Response(
        jsonEncode([
          {
            'id': 'v1',
            'slug': 'nile-acoustics',
            'nameEn': 'Nile Acoustics',
            'nameAr': 'نايل أكوستكس',
            'descriptionEn': 'Studio audio objects',
            'descriptionAr': 'أدوات صوتية',
            'status': 'Approved',
          }
        ]),
        200,
        headers: {'content-type': 'application/json'},
      );
    }

    if (path == '/api/v1/catalog/products') {
      return http.Response(
        jsonEncode({
          'totalCount': 1,
          'page': 1,
          'pageSize': 32,
          'items': [
            {
              'id': 'p1',
              'vendorStoreId': 'v1',
              'vendorNameEn': 'Nile Acoustics',
              'vendorNameAr': 'نايل أكوستكس',
              'sku': 'NA-DAC-01',
              'nameEn': 'Reference Desk DAC',
              'nameAr': 'محول صوت مكتبي مرجعي',
              'category': 'Audio',
              'price': 180.0,
              'currency': 'USD',
              'imageUrl': '',
              'availableQuantity': 9,
              'reservedQuantity': 0,
              'isLowStock': false,
              'averageRating': 4.8,
              'reviewCount': 5,
            }
          ],
        }),
        200,
        headers: {'content-type': 'application/json'},
      );
    }

    if (path == '/api/v1/auth/demo-login') {
      final body = jsonDecode(request.body) as Map<String, dynamic>;
      final role = body['role']?.toString() ?? 'Customer';
      return http.Response(
        jsonEncode({
          'user': {
            'id': 'u1',
            'email': '$role@souqcore.test'.toLowerCase(),
            'fullName': 'Demo $role',
            'role': role,
          },
          'tokens': {
            'accessToken': 'jwt-access-$role',
            'refreshToken': 'jwt-refresh-$role',
          },
        }),
        200,
        headers: {'content-type': 'application/json'},
      );
    }

    if (path == '/api/v1/cart') {
      return http.Response(
        jsonEncode({
          'cartId': 'c1',
          'totalAmount': 180.0,
          'currency': 'USD',
          'totalItemCount': 1,
          'vendorGroups': [
            {
              'vendorStoreId': 'v1',
              'vendorNameEn': 'Nile Acoustics',
              'vendorNameAr': 'نايل أكوستكس',
              'subtotal': 180.0,
              'items': [
                {
                  'productId': 'p1',
                  'sku': 'NA-DAC-01',
                  'nameEn': 'Reference Desk DAC',
                  'nameAr': 'محول صوت مكتبي مرجعي',
                  'imageUrl': '',
                  'unitPrice': 180.0,
                  'quantity': 1,
                  'lineTotal': 180.0,
                  'availableStock': 9,
                }
              ],
            }
          ],
        }),
        200,
        headers: {'content-type': 'application/json'},
      );
    }

    if (path == '/api/v1/wishlist') {
      return http.Response('[]', 200, headers: {'content-type': 'application/json'});
    }

    if (path == '/api/v1/notifications') {
      return http.Response(
        jsonEncode({'unreadCount': 0, 'items': []}),
        200,
        headers: {'content-type': 'application/json'},
      );
    }

    if (path == '/api/v1/account/settings') {
      return http.Response(
        jsonEncode({
          'email': 'customer@souqcore.test',
          'fullName': 'Demo Customer',
          'role': 'Customer',
          'preferredLanguage': 'en',
          'notifyOrderUpdates': true,
          'notifyPromotions': false,
          'addresses': [],
        }),
        200,
        headers: {'content-type': 'application/json'},
      );
    }

    if (path == '/api/v1/orders/checkout') {
      final body = jsonDecode(request.body) as Map<String, dynamic>;
      final provider = body['paymentProvider']?.toString() ?? 'Simulation';
      return http.Response(
        jsonEncode({
          'paymentProvider': provider,
          'checkoutUrl': provider == 'Paymob'
              ? 'https://accept.paymob.com/unifiedcheckout/?publicKey=pk&clientSecret=cs'
              : null,
          'order': {
            'id': 'o-paymob',
            'orderNumber': 'SC-20261231-PM01',
            'status': 'Reserved',
            'totalAmount': 180.0,
            'shippingCity': body['shippingCity'] ?? 'Cairo',
            'shippingAddress': body['shippingAddress'] ?? 'Tahrir',
            'vendorOrders': [],
          },
        }),
        201,
        headers: {'content-type': 'application/json'},
      );
    }

    if (path == '/api/v1/orders/paymob/confirm') {
      final body = jsonDecode(request.body) as Map<String, dynamic>;
      final ok = body['success'] == 'true';
      return http.Response(
        jsonEncode({
          'eventId': 'evt-1',
          'eventType': ok ? 'paymob.transaction.succeeded' : 'paymob.transaction.failed',
          'alreadyProcessed': false,
        }),
        200,
        headers: {'content-type': 'application/json'},
      );
    }

    if (path == '/api/v1/orders/my') {
      return http.Response(
        jsonEncode([
          {
            'id': 'o1',
            'orderNumber': 'SC-20261229-TEST',
            'status': 'Paid',
            'totalAmount': 180.0,
            'shippingCity': 'Cairo',
            'shippingAddress': '14 Nile Corniche',
            'vendorOrders': [
              {
                'id': 'vo1',
                'subOrderNumber': 'SC-SUB-1',
                'vendorStoreId': 'v1',
                'vendorNameEn': 'Nile Acoustics',
                'vendorNameAr': 'نايل أكوستكس',
                'status': 'Processing',
                'subtotalAmount': 180.0,
                'platformFeeAmount': 18.0,
                'vendorNetAmount': 162.0,
                'trackingCode': 'TRK-8821',
                'items': [
                  {
                    'productId': 'p1',
                    'sku': 'NA-DAC-01',
                    'nameEn': 'Reference Desk DAC',
                    'nameAr': 'محول صوت مكتبي مرجعي',
                    'quantity': 1,
                    'unitPrice': 180.0,
                    'lineTotal': 180.0,
                  }
                ],
              }
            ],
          }
        ]),
        200,
        headers: {'content-type': 'application/json'},
      );
    }

    return http.Response('{}', 404);
  });
}

void main() {
  TestWidgetsFlutterBinding.ensureInitialized();

  test('SouqI18n formats Western digits cleanly in English and Arabic', () {
    const ar = SouqI18n(true);
    expect(ar.formatUsd(120.5), r'$120.50');
    expect(ar.formatEgp(10, 50), '500.00 ج.م');
    expect(ar.formatDate(DateTime.utc(2026, 4, 15, 14, 30)), contains('2026-04-15'));
    expect(ar.categoryLabel('Audio'), 'الصوتيات');
  });

  test('SouqCoreApiClient resolves relative image URLs and stores tokens', () async {
    final storage = InMemoryTokenStorage();
    final api = SouqCoreApiClient(
      httpClient: _createMockHttp(),
      tokenStorage: storage,
      baseUrl: 'http://localhost:5265',
    );
    expect(api.resolveImageUrl('/images/products/a.jpg'), 'http://localhost:5265/images/products/a.jpg');
    final session = await api.demoLogin(role: 'Customer');
    expect(session.user.role, 'Customer');
    expect(await storage.readAccessToken(), 'jwt-access-Customer');
  });

  test('SouqCoreApiClient retries base URL discovery when server starts late', () async {
    bool serverReady = false;
    final client = MockClient((request) async {
      if (!serverReady) {
        throw Exception('Connection refused');
      }
      if (request.url.host == 'localhost' &&
          request.url.port == 5261 &&
          request.url.path == '/api/v1/config/public') {
        return http.Response('{"demoAuthEnabled":true}', 200);
      }
      return http.Response('{}', 404);
    });
    final api = SouqCoreApiClient(
      httpClient: client,
      tokenStorage: InMemoryTokenStorage(),
    );
    await api.ensureBaseUrlResolved();
    serverReady = true;
    await api.ensureBaseUrlResolved();
    expect(api.baseUrl, 'http://localhost:5261');
  });

  test('Paymob checkout and HMAC confirmation parse succeeded and failed responses', () async {
    final api = SouqCoreApiClient(
      httpClient: _createMockHttp(),
      tokenStorage: InMemoryTokenStorage(),
      baseUrl: 'http://localhost:5265',
    );
    final res = await api.checkout(
      shippingCity: 'Cairo',
      shippingAddress: 'Zamalek',
      idempotencyKey: 'idem-pm-1',
      paymentProvider: 'Paymob',
      returnUrl: paymobMobileReturnUrl,
    );
    expect(res.paymentProvider, 'Paymob');
    expect(res.checkoutUrl, contains('accept.paymob.com/unifiedcheckout'));

    final paid = await api.confirmPaymob({'hmac': 'abc', 'success': 'true'});
    expect(paid.succeeded, isTrue);

    final declined = await api.confirmPaymob({'hmac': 'abc', 'success': 'false'});
    expect(declined.succeeded, isFalse);
  });

  testWidgets('PaymobCheckoutScreen displays order reference, USD and EGP amounts cleanly',
      (WidgetTester tester) async {
    SharedPreferences.setMockInitialValues({});
    final api = SouqCoreApiClient(
      httpClient: _createMockHttp(),
      tokenStorage: InMemoryTokenStorage(),
      baseUrl: 'http://localhost:5265',
    );
    final state = SouqAppState(apiClient: api, enableRealtime: false);
    addTearDown(state.dispose);
    await state.bootstrap();
    final checkout = await api.checkout(
      shippingCity: 'Cairo',
      shippingAddress: 'Zamalek',
      idempotencyKey: 'idem-pm-2',
      paymentProvider: 'Paymob',
    );

    await tester.pumpWidget(
      MaterialApp(
        home: PaymobCheckoutScreen(state: state, checkout: checkout),
      ),
    );
    await tester.pump();

    expect(find.text('SC-20261231-PM01'), findsOneWidget);
    expect(find.textContaining('9000.00 EGP'), findsOneWidget);
    expect(find.text('Copy Paymob Link'), findsNothing);
    expect(tester.takeException(), isNull);
  });

  testWidgets('SouqCoreApp is Customer-only, blocks Vendor/Admin, and stays overflow-free on 320x640',
      (WidgetTester tester) async {
    SharedPreferences.setMockInitialValues({});
    final api = SouqCoreApiClient(
      httpClient: _createMockHttp(),
      tokenStorage: InMemoryTokenStorage(),
      baseUrl: 'http://localhost:5265',
    );
    final state = SouqAppState(apiClient: api, enableRealtime: false);
    addTearDown(state.dispose);

    await state.bootstrap();
    expect(
      state.config.googleAndroidClientId,
      '1078408892686-hfarvnv01j9t64rkrslhi7sseddsdnhi.apps.googleusercontent.com',
    );

    await tester.pumpWidget(SouqCoreApp(initialState: state));
    await tester.pump();
    await tester.pump(const Duration(milliseconds: 50));

    expect(find.text('SouqCore'), findsOneWidget);
    expect(find.text('Curated Independent Studios'), findsOneWidget);
    expect(
      find.text('Objects built to endure, direct from independent studios.'),
      findsOneWidget,
    );
    expect(find.text('Shop'), findsOneWidget);
    expect(find.text('Bag'), findsOneWidget);
    expect(find.text('My Orders'), findsOneWidget);
    expect(find.text('Account'), findsOneWidget);

    await tester.scrollUntilVisible(
      find.text('Reference Desk DAC'),
      240,
      scrollable: find
          .byWidgetPredicate(
            (w) => w is Scrollable && w.axisDirection == AxisDirection.down,
          )
          .first,
    );
    expect(find.text('Reference Desk DAC'), findsOneWidget);

    // Guest Auth tab shows ONLY Customer demo access (Vendor & Admin demos stripped).
    await tester.tap(find.text('Account'));
    await tester.pump();
    await tester.pump(const Duration(milliseconds: 50));
    expect(find.text('Demo Customer'), findsOneWidget);
    expect(find.text('Demo Vendor'), findsNothing);
    expect(find.text('Demo Admin'), findsNothing);

    await tester.tap(find.text('عربي'));
    await tester.pump();
    await tester.pump(const Duration(milliseconds: 50));
    await tester.tap(find.text('المتجر'));
    await tester.pump();
    await tester.pump(const Duration(milliseconds: 50));
    await tester.scrollUntilVisible(
      find.text('محول صوت مكتبي مرجعي'),
      240,
      scrollable: find
          .byWidgetPredicate(
            (w) => w is Scrollable && w.axisDirection == AxisDirection.down,
          )
          .first,
    );
    expect(find.text('محول صوت مكتبي مرجعي'), findsOneWidget);

    // Vendor & Admin logins are strictly blocked on the mobile app.
    final vendorSession = await api.demoLogin(role: 'Vendor');
    await expectLater(
      () => state.applyAuthSession(vendorSession),
      throwsA(isA<ApiException>()),
    );
    expect(state.user, isNull);

    final adminSession = await api.demoLogin(role: 'Admin');
    await expectLater(
      () => state.applyAuthSession(adminSession),
      throwsA(isA<ApiException>()),
    );
    expect(state.user, isNull);

    final customerSession = await api.demoLogin(role: 'Customer');
    await state.applyAuthSession(customerSession);
    await tester.pump();
    await tester.pump(const Duration(milliseconds: 50));
    expect(find.text('متاجر مستقلة منتقاة بعناية'), findsOneWidget);
    expect(
      find.text('منتجات صُممت لتدوم، مباشرة من متاجر مستقلة.'),
      findsOneWidget,
    );

    await tester.tap(find.text('السلة'));
    await tester.pump();
    await tester.pump(const Duration(milliseconds: 50));
    expect(find.text('حقيبة متعددة التجار'), findsOneWidget);

    await tester.tap(find.text('طلباتي'));
    await tester.pump();
    await tester.pump(const Duration(milliseconds: 50));
    expect(find.text('SC-20261229-TEST'), findsOneWidget);
    expect(find.textContaining('TRK-8821'), findsOneWidget);

    await tester.tap(find.text('حسابي'));
    await tester.pump();
    await tester.pump(const Duration(milliseconds: 50));
    expect(find.text('SignalR Live'), findsNothing);
    expect(find.text('Realtime Standby'), findsNothing);
    expect(find.text('http://localhost:5265'), findsNothing);
    expect(find.text('البيانات الشخصية'), findsOneWidget);

    // Narrow 320px phone renders every customer tab cleanly without RenderFlex overflow.
    tester.view.physicalSize = const Size(320, 640);
    tester.view.devicePixelRatio = 1.0;
    addTearDown(tester.view.resetPhysicalSize);
    addTearDown(tester.view.resetDevicePixelRatio);
    await state.applyAuthSession(customerSession);
    await tester.pump();
    await tester.pump(const Duration(milliseconds: 50));
    expect(tester.takeException(), isNull);

    for (final tabLabel in ['السلة', 'طلباتي', 'حسابي']) {
      await tester.tap(find.text(tabLabel));
      await tester.pump();
      await tester.pump(const Duration(milliseconds: 50));
      expect(tester.takeException(), isNull, reason: 'Failed on tab $tabLabel');
    }
  });

  test('SouqI18n resolves STOCK_INSUFFICIENT without leaking raw GUIDs and parses VALIDATION_FAILED errors', () async {
    const ar = SouqI18n(true);
    const en = SouqI18n(false);
    final arStock = ar.resolveError(
      'STOCK_INSUFFICIENT',
      'Insufficient stock for product 11111111-1111-1111-1111-111111111111',
    );
    expect(arStock, contains('المخزون'));
    expect(arStock, isNot(contains('11111111')));
    expect(en.resolveError('RATE_LIMIT_EXCEEDED', ''), contains('Too many requests'));
    expect(ar.resolveError('COUPON_EXPIRED', ''), contains('انتهت'));
    expect(ar.resolveError('NETWORK_ERROR', ''), contains('الاتصال'));

    final mockClient = MockClient((req) async {
      return http.Response(
        jsonEncode({
          'code': 'VALIDATION_FAILED',
          'detail': 'One or more validation errors occurred.',
          'errors': {
            'PostalCode': ['Postal code must be at most 20 characters.'],
          },
        }),
        400,
      );
    });
    final api = SouqCoreApiClient(
      httpClient: mockClient,
      tokenStorage: InMemoryTokenStorage(),
      baseUrl: 'http://localhost:5265',
    );
    addTearDown(api.dispose);

    await expectLater(
      () => api.fetchPublicConfig(),
      throwsA(
        isA<ApiException>()
            .having((e) => e.code, 'code', 'VALIDATION_FAILED')
            .having((e) => e.message, 'message', contains('Postal code')),
      ),
    );
  });

  test('SouqAppState resets authenticated session automatically when 401 refresh fails', () async {
    SharedPreferences.setMockInitialValues({});
    final storage = InMemoryTokenStorage();
    await storage.saveTokens('expired-access', 'expired-refresh');

    final mockClient = MockClient((req) async {
      if (req.url.path == '/api/v1/auth/refresh') {
        return http.Response(jsonEncode({'code': 'REFRESH_TOKEN_EXPIRED'}), 401);
      }
      if (req.url.path == '/api/v1/cart/items') {
        return http.Response(jsonEncode({'code': 'AUTH_REQUIRED'}), 401);
      }
      return http.Response('{}', 200);
    });

    final api = SouqCoreApiClient(
      httpClient: mockClient,
      tokenStorage: storage,
      baseUrl: 'http://localhost:5265',
    );
    await api.loadStoredTokens();

    final state = SouqAppState(apiClient: api, enableRealtime: false);
    addTearDown(state.dispose);
    state.user = const AuthUser(
      id: 'u1',
      email: 'customer@souqcore.dev',
      fullName: 'Omar Khaled',
      role: 'Customer',
    );

    await expectLater(
      () => state.addToCart('p1'),
      throwsA(isA<ApiException>().having((e) => e.code, 'code', 'SESSION_EXPIRED')),
    );
    expect(state.user, isNull);
    expect(state.isAuthenticated, isFalse);
  });

  testWidgets('Guest OrdersScreen contains no SignalR developer leak', (WidgetTester tester) async {
    SharedPreferences.setMockInitialValues({});
    final api = SouqCoreApiClient(
      httpClient: _createMockHttp(),
      tokenStorage: InMemoryTokenStorage(),
      baseUrl: 'http://localhost:5265',
    );
    final state = SouqAppState(apiClient: api, enableRealtime: false);
    addTearDown(state.dispose);
    await state.bootstrap();

    await tester.pumpWidget(SouqCoreApp(initialState: state));
    await tester.pump();
    await tester.pump(const Duration(milliseconds: 50));

    await tester.tap(find.text('My Orders'));
    await tester.pump();
    await tester.pump(const Duration(milliseconds: 50));

    expect(find.textContaining('SignalR'), findsNothing);
    expect(find.textContaining('instant shipping updates'), findsOneWidget);
  });

  test('VendorOrderDto parses refund approval fields cleanly', () {
    final dto = VendorOrderDto.fromJson({
      'id': 'vo-1',
      'subOrderNumber': 'SC-20261231-01',
      'vendorStoreId': 'v1',
      'vendorNameEn': 'Nord Audio',
      'vendorNameAr': 'نورد',
      'status': 'Shipped',
      'subtotalAmount': 120.0,
      'platformFeeAmount': 12.0,
      'vendorNetAmount': 108.0,
      'refundRequestStatus': 'PendingApproval',
      'refundReason': 'Damaged parcel',
      'refundReviewNote': 'Awaiting warehouse check',
    });

    expect(dto.refundRequestStatus, 'PendingApproval');
    expect(dto.refundReason, 'Damaged parcel');
    expect(dto.refundReviewNote, 'Awaiting warehouse check');
  });

  test('PaymobConfirmResult does not treat replayed failures or late auto-refunds as succeeded', () {
    final replayedFail = PaymobConfirmResult.fromJson({
      'eventId': 'txn_1',
      'eventType': 'paymob.transaction.failed',
      'alreadyProcessed': true,
      'latePaymentRefundTriggered': false,
    });
    expect(replayedFail.succeeded, isFalse);

    final lateAutoRefund = PaymobConfirmResult.fromJson({
      'eventId': 'txn_2',
      'eventType': 'paymob.transaction.succeeded',
      'alreadyProcessed': false,
      'latePaymentRefundTriggered': true,
    });
    expect(lateAutoRefund.succeeded, isFalse);

    final genuineSuccess = PaymobConfirmResult.fromJson({
      'eventId': 'txn_3',
      'eventType': 'paymob.transaction.succeeded',
      'alreadyProcessed': true,
      'latePaymentRefundTriggered': false,
    });
    expect(genuineSuccess.succeeded, isTrue);
  });

  testWidgets('WebMobileViewportFrame constrains desktop web to phone width while preserving narrow phones', (tester) async {
    Size? observedSize;

    Widget buildProbe({required Size screenSize}) {
      return MediaQuery(
        data: MediaQueryData(size: screenSize),
        child: WebMobileViewportFrame(
          forceDesktopFrame: true,
          child: Builder(
            builder: (context) {
              observedSize = MediaQuery.sizeOf(context);
              return const SizedBox.expand();
            },
          ),
        ),
      );
    }

    tester.view.physicalSize = const Size(1280, 840);
    tester.view.devicePixelRatio = 1.0;
    addTearDown(tester.view.reset);

    await tester.pumpWidget(buildProbe(screenSize: const Size(1280, 840)));
    expect(observedSize?.width, WebMobileViewportFrame.maxPhoneWidth);
    expect(observedSize?.height, 812.0);

    await tester.pumpWidget(buildProbe(screenSize: const Size(390, 844)));
    expect(observedSize?.width, 390.0);
    expect(observedSize?.height, 844.0);
  });
}
