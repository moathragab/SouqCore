import 'package:flutter/foundation.dart';
import 'package:material_ui/material_ui.dart';
import 'package:webview_flutter/webview_flutter.dart';

bool get supportsEmbeddedPaymobWebView =>
    !kIsWeb &&
    (defaultTargetPlatform == TargetPlatform.android ||
        defaultTargetPlatform == TargetPlatform.iOS) &&
    WebViewPlatform.instance != null;

bool get supportsPopupPaymobWindow => false;

VoidCallback? openPaymobPopup(
  String checkoutUrl,
  void Function(Map<String, String> params) onCallback,
) =>
    null;

Widget buildPaymobEmbeddedWebView({
  required String checkoutUrl,
  required String returnUrlPrefix,
  required void Function(double progress) onProgress,
  required void Function(Map<String, String> queryParams) onCallbackUrlReached,
  required void Function(String errorMessage) onLoadError,
}) {
  return _PaymobNativeWebView(
    checkoutUrl: checkoutUrl,
    returnUrlPrefix: returnUrlPrefix,
    onProgress: onProgress,
    onCallbackUrlReached: onCallbackUrlReached,
    onLoadError: onLoadError,
  );
}

class _PaymobNativeWebView extends StatefulWidget {
  final String checkoutUrl;
  final String returnUrlPrefix;
  final void Function(double progress) onProgress;
  final void Function(Map<String, String> queryParams) onCallbackUrlReached;
  final void Function(String errorMessage) onLoadError;

  const _PaymobNativeWebView({
    required this.checkoutUrl,
    required this.returnUrlPrefix,
    required this.onProgress,
    required this.onCallbackUrlReached,
    required this.onLoadError,
  });

  @override
  State<_PaymobNativeWebView> createState() => _PaymobNativeWebViewState();
}

class _PaymobNativeWebViewState extends State<_PaymobNativeWebView> {
  late final WebViewController _controller;
  bool _callbackHandled = false;

  bool _isCallbackUrl(String rawUrl) {
    if (rawUrl.startsWith(widget.returnUrlPrefix)) return true;
    final uri = Uri.tryParse(rawUrl);
    if (uri == null) return false;
    return uri.path.contains('paymob-callback') &&
        (uri.queryParameters.containsKey('hmac') ||
            uri.queryParameters.containsKey('success'));
  }

  void _handleCallback(String rawUrl) {
    if (_callbackHandled) return;
    _callbackHandled = true;
    final uri = Uri.tryParse(rawUrl);
    widget.onCallbackUrlReached(uri?.queryParameters ?? const {});
  }

  @override
  void initState() {
    super.initState();
    _controller = WebViewController()
      ..setJavaScriptMode(JavaScriptMode.unrestricted)
      ..setBackgroundColor(const Color(0xFFF7F5F0))
      ..setNavigationDelegate(
        NavigationDelegate(
          onProgress: (p) => widget.onProgress(p / 100.0),
          onPageStarted: (url) {
            if (_isCallbackUrl(url)) {
              _handleCallback(url);
            }
          },
          onNavigationRequest: (request) {
            if (_isCallbackUrl(request.url)) {
              _handleCallback(request.url);
              return NavigationDecision.prevent;
            }
            return NavigationDecision.navigate;
          },
          onWebResourceError: (err) {
            if ((err.isForMainFrame ?? true) && !_callbackHandled) {
              widget.onLoadError(err.description);
            }
          },
        ),
      )
      ..loadRequest(Uri.parse(widget.checkoutUrl));
  }

  @override
  Widget build(BuildContext context) {
    return WebViewWidget(controller: _controller);
  }
}
