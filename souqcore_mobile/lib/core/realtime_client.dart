import 'dart:async';
import 'dart:convert';
import 'package:flutter/foundation.dart';
import 'package:http/http.dart' as http;
import 'package:web_socket_channel/web_socket_channel.dart';

typedef RealtimeEventCallback = void Function(String target, List<dynamic> args);

class SouqCoreRealtimeClient {
  static const _sep = '\u001e';

  final String Function() baseUrlProvider;
  final String? Function() accessTokenProvider;
  final RealtimeEventCallback onEvent;
  final void Function(bool connected)? onConnectionChanged;
  final http.Client _http;

  WebSocketChannel? _channel;
  StreamSubscription<dynamic>? _subscription;
  Timer? _reconnectTimer;
  Timer? _heartbeatTimer;

  bool _active = false;
  bool _disposed = false;
  bool _connected = false;
  int _attempt = 0;

  SouqCoreRealtimeClient({
    required this.baseUrlProvider,
    required this.accessTokenProvider,
    required this.onEvent,
    this.onConnectionChanged,
    http.Client? httpClient,
  }) : _http = httpClient ?? http.Client();

  bool get isConnected => _connected;

  void start() {
    if (_disposed) return;
    _active = true;
    _attempt = 0;
    _connect();
  }

  void stop() {
    _active = false;
    _reconnectTimer?.cancel();
    _reconnectTimer = null;
    _teardownChannel();
    _setConnected(false);
  }

  void dispose() {
    _disposed = true;
    stop();
    _http.close();
  }

  void _setConnected(bool value) {
    if (_connected == value) return;
    _connected = value;
    onConnectionChanged?.call(value);
  }

  void _teardownChannel() {
    _heartbeatTimer?.cancel();
    _heartbeatTimer = null;
    _subscription?.cancel();
    _subscription = null;
    try {
      _channel?.sink.close();
    } catch (_) {}
    _channel = null;
  }

  Future<void> _connect() async {
    if (_disposed || !_active) return;
    final token = accessTokenProvider();
    final hasToken = token != null && token.isNotEmpty;

    _teardownChannel();

    try {
      final base = baseUrlProvider();
      final negUri = Uri.parse('$base/hubs/souqcore/negotiate?negotiateVersion=1');
      final negHeaders = <String, String>{'Accept': 'application/json'};
      if (hasToken) {
        negHeaders['Authorization'] = 'Bearer $token';
      }
      final negRes = await _http.post(negUri, headers: negHeaders).timeout(const Duration(seconds: 8));

      if (hasToken && (negRes.statusCode == 401 || negRes.statusCode == 403)) {
        _active = false;
        _setConnected(false);
        return;
      }

      if (negRes.statusCode < 200 || negRes.statusCode >= 300) {
        _scheduleReconnect();
        return;
      }

      final negData = jsonDecode(negRes.body) as Map<String, dynamic>;
      final connToken = (negData['connectionToken'] ?? negData['connectionId'])?.toString() ?? '';
      if (connToken.isEmpty) {
        _scheduleReconnect();
        return;
      }

      final parsed = Uri.parse(base);
      final wsScheme = parsed.scheme == 'https' ? 'wss' : 'ws';
      final wsParams = <String, String>{'id': connToken};
      if (hasToken) {
        wsParams['access_token'] = token;
      }
      final wsUri = parsed.replace(
        scheme: wsScheme,
        path: '/hubs/souqcore',
        queryParameters: wsParams,
      );

      final channel = WebSocketChannel.connect(wsUri);
      await channel.ready.timeout(const Duration(seconds: 8));
      if (_disposed || !_active) {
        await channel.sink.close();
        return;
      }

      _channel = channel;
      channel.sink.add('{"protocol":"json","version":1}$_sep');
      _attempt = 0;
      _setConnected(true);

      _heartbeatTimer = Timer.periodic(const Duration(seconds: 15), (_) {
        if (!_disposed && _active && _channel != null) {
          try {
            _channel!.sink.add('{"type":6}$_sep');
          } catch (_) {}
        }
      });

      _subscription = channel.stream.listen(
        _handleMessage,
        onError: (_) {
          _setConnected(false);
          _scheduleReconnect();
        },
        onDone: () {
          _setConnected(false);
          _scheduleReconnect();
        },
        cancelOnError: true,
      );
    } catch (e) {
      if (kDebugMode) {
        debugPrint('SignalR connect failed: $e');
      }
      _setConnected(false);
      _scheduleReconnect();
    }
  }

  void _handleMessage(dynamic raw) {
    if (_disposed || raw is! String) return;
    final frames = raw.split(_sep);
    for (final frame in frames) {
      final trimmed = frame.trim();
      if (trimmed.isEmpty) continue;
      try {
        final msg = jsonDecode(trimmed);
        if (msg is! Map<String, dynamic>) continue;
        final type = (msg['type'] as num?)?.toInt();
        if (type == 6) {
          _channel?.sink.add('{"type":6}$_sep');
        } else if (type == 7) {
          _setConnected(false);
          _scheduleReconnect();
        } else if (type == 1) {
          final target = msg['target']?.toString() ?? '';
          final args = msg['arguments'] as List<dynamic>? ?? const [];
          if (target.isNotEmpty) {
            onEvent(target, args);
          }
        }
      } catch (_) {}
    }
  }

  void _scheduleReconnect() {
    if (_disposed || !_active) return;
    if (_reconnectTimer?.isActive ?? false) return;
    _attempt += 1;
    final seconds = (_attempt <= 1)
        ? 2
        : (_attempt == 2)
            ? 4
            : (_attempt == 3)
                ? 8
                : 15;
    _reconnectTimer = Timer(Duration(seconds: seconds), () {
      _reconnectTimer = null;
      _connect();
    });
  }
}
