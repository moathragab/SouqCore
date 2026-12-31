import 'dart:js_interop';
import 'package:material_ui/material_ui.dart';

@JS('window.open')
external JSObject? _windowOpen(String url, String target, String features);

@JS('window.addEventListener')
external void _addWindowListener(String type, JSFunction listener);

@JS('window.removeEventListener')
external void _removeWindowListener(String type, JSFunction listener);

extension type _JsMessageEvent(JSObject _) implements JSObject {
  external JSAny? get data;
  external String get origin;
}

bool get supportsEmbeddedPaymobWebView => false;
bool get supportsPopupPaymobWindow => true;

Widget buildPaymobEmbeddedWebView({
  required String checkoutUrl,
  required String returnUrlPrefix,
  required void Function(double progress) onProgress,
  required void Function(Map<String, String> queryParams) onCallbackUrlReached,
  required void Function(String errorMessage) onLoadError,
}) {
  return const SizedBox.shrink();
}

VoidCallback? openPaymobPopup(
  String checkoutUrl,
  void Function(Map<String, String> params) onCallback,
) {
  _windowOpen(
    checkoutUrl,
    'SouqCorePaymob',
    'width=460,height=740,menubar=no,toolbar=no,location=yes,status=no,resizable=yes,scrollbars=yes',
  );

  late final JSFunction handler;
  handler = (JSObject rawEvent) {
    final evt = _JsMessageEvent(rawEvent);
    if (evt.origin != Uri.base.origin) return;
    final payload = evt.data.dartify();
    if (payload is Map && payload['type'] == 'souqcore_paymob_callback') {
      final rawParams = payload['params'];
      final mapped = <String, String>{};
      if (rawParams is Map) {
        for (final entry in rawParams.entries) {
          if (entry.key != null && entry.value != null) {
            mapped[entry.key.toString()] = entry.value.toString();
          }
        }
      }
      if (mapped.isNotEmpty) {
        onCallback(mapped);
      }
    }
  }.toJS;

  _addWindowListener('message', handler);
  return () => _removeWindowListener('message', handler);
}
