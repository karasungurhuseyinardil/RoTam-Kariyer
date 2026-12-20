import 'dart:async';
import 'package:firebase_core/firebase_core.dart';
import 'package:firebase_messaging/firebase_messaging.dart';
import 'package:flutter/foundation.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';
import 'api.dart';
import 'navigation_key.dart';

final pushServiceProvider = Provider<PushService>((ref) {
  final service = PushService(ref.read(apiProvider));
  ref.onDispose(service.dispose);
  return service;
});
final pushLifecycleProvider = Provider<void>((ref) {
  final phase = ref.watch(sessionProvider);
  final service = ref.watch(pushServiceProvider);
  if (phase == SessionPhase.member) unawaited(service.startIfEnabled());
  else service.stop();
});

class PushService {
  final ApiClient api;
  StreamSubscription<String>? _refresh;
  StreamSubscription<RemoteMessage>? _opened;
  bool _started = false;
  PushService(this.api);
  static const _project = String.fromEnvironment('FIREBASE_PROJECT_ID');
  static const _sender = String.fromEnvironment('FIREBASE_SENDER_ID');
  static const _androidApp = String.fromEnvironment('FIREBASE_ANDROID_APP_ID');
  static const _iosApp = String.fromEnvironment('FIREBASE_IOS_APP_ID');
  static const _androidKey = String.fromEnvironment('FIREBASE_ANDROID_API_KEY');
  static const _iosKey = String.fromEnvironment('FIREBASE_IOS_API_KEY');
  bool get configured => _project.isNotEmpty && _sender.isNotEmpty &&
      ((defaultTargetPlatform == TargetPlatform.android && _androidApp.isNotEmpty && _androidKey.isNotEmpty) ||
       (defaultTargetPlatform == TargetPlatform.iOS && _iosApp.isNotEmpty && _iosKey.isNotEmpty));
  Future<void> _init() async {
    if (!configured) throw const ApiFailure('Bildirim hizmeti bu sürümde yapılandırılmadı.');
    if (Firebase.apps.isNotEmpty) return;
    final ios = defaultTargetPlatform == TargetPlatform.iOS;
    await Firebase.initializeApp(options: FirebaseOptions(apiKey: ios ? _iosKey : _androidKey,
      appId: ios ? _iosApp : _androidApp, messagingSenderId: _sender, projectId: _project,
      iosBundleId: ios ? 'com.rotam.rotamMobile' : null));
  }
  Future<void> enable() async {
    await _init();
    final messaging = FirebaseMessaging.instance;
    final permission = await messaging.requestPermission();
    if (permission.authorizationStatus == AuthorizationStatus.denied) {
      throw const ApiFailure('Cihaz bildirim izni verilmedi.');
    }
    if (defaultTargetPlatform == TargetPlatform.iOS) {
      final apns = await messaging.getAPNSToken();
      if (apns == null) throw const ApiFailure('Apple bildirim belirteci henüz hazır değil. Tekrar dene.');
    }
    final token = await messaging.getToken();
    if (token == null) throw const ApiFailure('Bildirim belirteci alınamadı.');
    await _register(token);
    await api.storage.write(key: 'push_opt_in', value: '1');
    _listen();
  }
  Future<void> _register(String token) async {
    await api.request('POST', '/me/push-devices', data: {'token': token,
      'platform': defaultTargetPlatform == TargetPlatform.iOS ? 'ios' : 'android'});
    await api.storage.write(key: 'push_token', value: token);
  }
  void _listen() {
    if (_started) return;
    _started = true;
    _refresh = FirebaseMessaging.instance.onTokenRefresh.listen((token) async {
      try { await _register(token); } catch (_) {}
    });
    _opened = FirebaseMessaging.onMessageOpenedApp.listen((_) {
      final context = rootNavigatorKey.currentContext;
      if (context != null && context.mounted) context.go('/bildirimler');
    });
  }
  Future<void> startIfEnabled() async {
    try {
      if (await api.storage.read(key: 'push_opt_in') != '1' || !configured) return;
      await _init();
      final token = await FirebaseMessaging.instance.getToken();
      if (token != null) { await _register(token); _listen(); }
    } catch (_) {}
  }
  Future<bool> isEnabled() async => await api.storage.read(key: 'push_opt_in') == '1';
  Future<void> disable() async {
    final token = await api.storage.read(key: 'push_token');
    if (token != null) await api.request('DELETE', '/me/push-devices/current', data: {'token': token});
    await api.storage.delete(key: 'push_opt_in');
    await api.storage.delete(key: 'push_token');
    stop();
  }
  void stop() { _refresh?.cancel(); _opened?.cancel(); _refresh = null; _opened = null; _started = false; }
  void dispose() => stop();
}
