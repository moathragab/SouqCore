import 'package:google_sign_in_web/web_only.dart' as web_only;
import 'package:material_ui/material_ui.dart';

final Map<String, web_only.GSIButtonConfiguration> _configs = {};
final Map<String, Widget> _cachedButtons = {};

Widget buildGoogleWebSignInButton({bool isArabic = false}) {
  final locale = isArabic ? 'ar' : 'en';
  return _cachedButtons.putIfAbsent(locale, () {
    final config = _configs.putIfAbsent(
      locale,
      () => web_only.GSIButtonConfiguration(
        theme: web_only.GSIButtonTheme.outline,
        size: web_only.GSIButtonSize.large,
        shape: web_only.GSIButtonShape.pill,
        text: web_only.GSIButtonText.continueWith,
        minimumWidth: 268,
        locale: locale,
      ),
    );
    return Padding(
      key: ValueKey('souq-gsi-web-$locale'),
      padding: const EdgeInsets.fromLTRB(14, 4, 14, 8),
      child: SizedBox(
        width: double.infinity,
        height: 48,
        child: Center(
          child: RepaintBoundary(
            child: web_only.renderButton(configuration: config),
          ),
        ),
      ),
    );
  });
}
