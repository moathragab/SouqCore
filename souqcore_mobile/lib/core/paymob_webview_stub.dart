import 'package:material_ui/material_ui.dart';

bool get supportsEmbeddedPaymobWebView => false;
bool get supportsPopupPaymobWindow => false;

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
) =>
    null;
