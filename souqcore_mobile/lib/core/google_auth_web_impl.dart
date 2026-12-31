import 'dart:async';
import 'dart:js_interop';
import 'dart:js_interop_unsafe';
import 'dart:ui_web' as ui_web;
import 'package:material_ui/material_ui.dart';

@JS('document.createElement')
external _JsElement _createElement(String tag);

extension type _JsElement(JSObject _) implements JSObject {
  external _JsStyle get style;
  external void appendChild(_JsElement child);
  external int get childElementCount;
}

extension type _JsStyle(JSObject _) implements JSObject {
  external set width(String value);
  external set height(String value);
  external set display(String value);
  external set alignItems(String value);
  external set justifyContent(String value);
  external set boxSizing(String value);
  external set overflow(String value);
}

final Set<String> _registeredViewTypes = <String>{};
final Map<String, Widget> _cachedButtons = <String, Widget>{};

JSObject? _resolveGsiId() {
  final google = globalContext['google'];
  if (!google.isA<JSObject>()) return null;
  final accounts = (google as JSObject)['accounts'];
  if (!accounts.isA<JSObject>()) return null;
  final id = (accounts as JSObject)['id'];
  return id.isA<JSObject>() ? id as JSObject : null;
}

void _renderGsiButton(_JsElement target, String locale, {int attempt = 0}) {
  if (target.childElementCount > 0) return;
  final gsiId = _resolveGsiId();
  if (gsiId != null) {
    final opts = <String, Object>{
      'theme': 'outline',
      'size': 'large',
      'shape': 'pill',
      'text': 'continue_with',
      'width': 256,
      'locale': locale,
    }.jsify();
    gsiId.callMethod('renderButton'.toJS, target, opts);
    return;
  }
  if (attempt < 10) {
    unawaited(
      Future<void>.delayed(const Duration(milliseconds: 120), () {
        _renderGsiButton(target, locale, attempt: attempt + 1);
      }),
    );
  }
}

Widget buildGoogleWebSignInButton({bool isArabic = false}) {
  final locale = isArabic ? 'ar' : 'en';
  final viewType = 'souqcore-gsi-pill-$locale';

  if (_registeredViewTypes.add(viewType)) {
    ui_web.platformViewRegistry.registerViewFactory(viewType, (int _) {
      final host = _createElement('div');
      host.style
        ..width = '100%'
        ..height = '100%'
        ..display = 'flex'
        ..alignItems = 'center'
        ..justifyContent = 'center'
        ..boxSizing = 'border-box'
        ..overflow = 'visible';

      final target = _createElement('div');
      target.style
        ..display = 'inline-flex'
        ..alignItems = 'center'
        ..justifyContent = 'center'
        ..overflow = 'visible';

      host.appendChild(target);
      _renderGsiButton(target, locale);
      return host;
    });
  }

  return _cachedButtons.putIfAbsent(locale, () {
    return Padding(
      key: ValueKey('souq-gsi-web-$locale'),
      padding: const EdgeInsets.fromLTRB(12, 4, 12, 8),
      child: Center(
        child: SizedBox(
          width: 300,
          height: 54,
          child: HtmlElementView(viewType: viewType),
        ),
      ),
    );
  });
}
