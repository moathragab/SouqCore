import 'package:material_ui/material_ui.dart';
import 'paymob_webview_stub.dart'
    if (dart.library.io) 'paymob_webview_native.dart'
    if (dart.library.js_interop) 'paymob_webview_web.dart' as impl;

const String paymobMobileReturnUrl = 'https://souqcore.local/paymob-callback';

bool get supportsEmbeddedPaymobWebView => impl.supportsEmbeddedPaymobWebView;
bool get supportsPopupPaymobWindow => impl.supportsPopupPaymobWindow;

Widget buildPaymobEmbeddedWebView({
  required String checkoutUrl,
  required String returnUrlPrefix,
  required void Function(double progress) onProgress,
  required void Function(Map<String, String> queryParams) onCallbackUrlReached,
  required void Function(String errorMessage) onLoadError,
}) =>
    impl.buildPaymobEmbeddedWebView(
      checkoutUrl: checkoutUrl,
      returnUrlPrefix: returnUrlPrefix,
      onProgress: onProgress,
      onCallbackUrlReached: onCallbackUrlReached,
      onLoadError: onLoadError,
    );

VoidCallback? openPaymobPopup(
  String checkoutUrl,
  void Function(Map<String, String> params) onCallback,
) =>
    impl.openPaymobPopup(checkoutUrl, onCallback);
