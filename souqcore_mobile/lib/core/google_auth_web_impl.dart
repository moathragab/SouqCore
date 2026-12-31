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
        minimumWidth: 320,
        locale: locale,
      ),
    );
    return SizedBox(
      key: ValueKey('souq-gsi-web-$locale'),
      width: double.infinity,
      height: 50,
      child: Align(
        alignment: Alignment.topCenter,
        child: RepaintBoundary(
          child: web_only.renderButton(configuration: config),
        ),
      ),
    );
  });
}
