import 'dart:async';
import 'package:dio/dio.dart';
import 'package:flutter/foundation.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_secure_storage/flutter_secure_storage.dart';

class ApiFailure implements Exception {
  final String message;
  final int? status;
  const ApiFailure(this.message, [this.status]);
  @override
  String toString() => message;
}

final apiProvider = Provider<ApiClient>((ref) {
  final client = ApiClient();
  ref.onDispose(client.close);
  return client;
});

class ApiClient {
  static const _configuredUrl = String.fromEnvironment('API_BASE_URL');
  static String get baseUrl {
    final fallback = defaultTargetPlatform == TargetPlatform.android
        ? 'http://10.0.2.2:5080/api/v1' : 'http://127.0.0.1:5080/api/v1';
    final url = _configuredUrl.isEmpty ? fallback : _configuredUrl;
    final uri = Uri.parse(url);
    if ((kReleaseMode && uri.scheme != 'https') || !['http', 'https'].contains(uri.scheme)
        || uri.host.isEmpty || uri.userInfo.isNotEmpty || uri.hasQuery || uri.hasFragment) {
      throw StateError('Geçerli bir HTTPS API adresi yapılandırılmalı.');
    }
    return url.replaceFirst(RegExp(r'/$'), '');
  }
  final Dio _dio;
  final FlutterSecureStorage storage;
  String? _access;
  Future<bool>? _refreshing;
  int _generation = 0;
  VoidCallback? onExpired;
  ApiClient({Dio? dio, FlutterSecureStorage? storage})
    : _dio = dio ?? Dio(BaseOptions(baseUrl: baseUrl, connectTimeout: const Duration(seconds: 15),
        receiveTimeout: const Duration(seconds: 60), followRedirects: false)),
      storage = storage ?? const FlutterSecureStorage();

  Future<void> _captureCookie(Response<dynamic> response) async {
    for (final header in response.headers.map['set-cookie'] ?? <String>[]) {
      final match = RegExp(r'(?:^|,\s*)rotam_refresh=([^;]+)').firstMatch(header);
      if (match != null && match.group(1)!.isNotEmpty) {
        await storage.write(key: 'refresh_cookie', value: match.group(1));
        return;
      }
    }
  }
  Future<void> login(String email, String password) async {
    final generation = ++_generation;
    try {
      final r = await _dio.post<dynamic>('/auth/login', data: {'email': email, 'password': password});
      if (generation != _generation) return;
      await _captureCookie(r);
      _access = r.data['accessToken'] as String;
    } on DioException catch (e) { throw _failure(e); }
  }
  Future<bool> restore() => _refreshing ??= _refresh().whenComplete(() => _refreshing = null);
  Future<bool> _refresh() async {
    final generation = _generation;
    final cookie = await storage.read(key: 'refresh_cookie');
    if (cookie == null) return false;
    try {
      final r = await _dio.post<dynamic>('/auth/refresh', options: Options(headers: {
        'Cookie': 'rotam_refresh=$cookie', 'X-Requested-With': 'RoTam',
      }));
      if (generation != _generation) return false;
      await _captureCookie(r);
      _access = r.data['accessToken'] as String;
      return true;
    } on DioException catch (e) {
      if (e.response?.statusCode == 401 || e.response?.statusCode == 400) {
        if (generation == _generation) {
          _access = null;
          await storage.delete(key: 'refresh_cookie');
          onExpired?.call();
        }
      }
      return false;
    }
  }
  Future<dynamic> request(String method, String path, {dynamic data, Map<String, dynamic>? query}) async {
    Future<Response<dynamic>> send() => _dio.request<dynamic>(path, data: data, queryParameters: query,
      options: Options(method: method, headers: {if (_access != null) 'Authorization': 'Bearer $_access'}));
    try { return (await send()).data; }
    on DioException catch (e) {
      if (e.response?.statusCode == 401 && _access != null) {
        if (await restore()) {
          try { return (await send()).data; } on DioException catch (retry) { throw _failure(retry); }
        }
        onExpired?.call();
      }
      throw _failure(e);
    }
  }
  Future<void> logout() async {
    ++_generation;
    final cookie = await storage.read(key: 'refresh_cookie');
    try {
      if (cookie != null) {
        await _dio.post<dynamic>('/auth/logout', options: Options(headers: {
          'Cookie': 'rotam_refresh=$cookie', 'X-Requested-With': 'RoTam',
        }));
      }
    } finally {
      _access = null;
      await storage.delete(key: 'refresh_cookie');
      await storage.delete(key: 'push_opt_in');
      await storage.delete(key: 'push_token');
    }
  }
  ApiFailure _failure(DioException e) {
    final status = e.response?.statusCode;
    final data = e.response?.data;
    final detail = data is Map ? (data['error'] ?? data['detail']) : null;
    final path = e.requestOptions.path;
    if ((status == 401 || status == 403) && (path.startsWith('/jobs') || path.startsWith('/public-jobs'))) {
      return ApiFailure(status == 401 ? 'İlanları görmek için giriş yap veya ücretsiz üye ol.' : 'İlanlar için hesabında aktif bir üyelik gerekiyor.', status);
    }
    if (detail is String && detail.isNotEmpty) return ApiFailure(detail, status);
    return ApiFailure(switch (status) {
      400 => 'Bilgileri kontrol edip tekrar dene.',
      401 => 'Oturum veya giriş bilgileri doğrulanamadı.',
      403 => 'Bu işlem için ilgili aktif üyelik gerekiyor.',
      404 => 'Kayıt bulunamadı.',
      429 => 'Çok fazla istek gönderildi. Daha sonra tekrar dene.',
      503 => 'Hizmet henüz yapılandırılmadı.',
      _ => status == null ? 'Sunucuya ulaşılamıyor.' : 'İşlem tamamlanamadı.',
    }, status);
  }
  void close() => _dio.close(force: true);
}

enum SessionPhase { loading, guest, member }
final sessionProvider = NotifierProvider<SessionController, SessionPhase>(SessionController.new);
class SessionController extends Notifier<SessionPhase> {
  late final ApiClient api;
  @override
  SessionPhase build() {
    api = ref.read(apiProvider);
    api.onExpired = () { state = SessionPhase.guest; };
    Future.microtask(() async {
      final ok = await api.restore();
      if (state == SessionPhase.loading) state = ok ? SessionPhase.member : SessionPhase.guest;
    });
    return SessionPhase.loading;
  }
  Future<void> login(String email, String password) async {
    await api.login(email, password);
    state = SessionPhase.member;
  }
  Future<void> logout() async {
    try {
      final token = await api.storage.read(key: 'push_token');
      if (token != null) {
        try { await api.request('DELETE', '/me/push-devices/current', data: {'token': token}); } catch (_) {}
      }
      await api.logout();
    } catch (_) {
      await api.storage.delete(key: 'refresh_cookie');
      await api.storage.delete(key: 'push_opt_in');
      await api.storage.delete(key: 'push_token');
    } finally { state = SessionPhase.guest; }
  }
}
