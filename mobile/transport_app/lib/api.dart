import 'i18n.dart';
import 'dart:convert';
import 'dart:typed_data';

import 'package:flutter/foundation.dart';
import 'package:http/http.dart' as http;
import 'package:http_parser/http_parser.dart';
import 'package:shared_preferences/shared_preferences.dart';

/// Lỗi nghiệp vụ trả về từ máy chủ ({message}).
class ApiException implements Exception {
  ApiException(this.message, [this.status = 0]);
  final String message;
  final int status;
  @override
  String toString() => message;
}

/// Gọi REST API /api/v1 của hệ thống quản lý vận chuyển (JWT Bearer).
class Api {
  Api._();
  static final Api instance = Api._();

  static String get _offline => tr('Không kết nối được máy chủ. Kiểm tra mạng hoặc địa chỉ máy chủ.');

  /// Bản web nằm cùng máy chủ với API; bản Android nhập địa chỉ ở màn hình đăng nhập.
  String baseUrl = kIsWeb ? Uri.base.origin : 'http://192.168.1.10:8180';
  String? token;
  Map<String, dynamic>? user;
  void Function()? onUnauthorized;

  Map<String, String> get authHeaders => {if (token != null) 'Authorization': 'Bearer $token'};
  String get kind => '${user?['kind'] ?? ''}';
  bool can(String permission) => (user?['permissions'] as List?)?.contains(permission) ?? false;

  Future<void> load() async {
    final p = await SharedPreferences.getInstance();
    if (!kIsWeb) baseUrl = p.getString('baseUrl') ?? baseUrl;
    token = p.getString('token');
    final u = p.getString('user');
    if (u != null) user = jsonDecode(u) as Map<String, dynamic>;
    if (token == null) return;
    try {
      user = Map<String, dynamic>.from(await get('/me') as Map);
    } on ApiException catch (e) {
      // mất mạng thì giữ phiên cũ, chỉ đăng xuất khi máy chủ từ chối
      if (e.status != 0) await logout();
    }
  }

  String get _base => baseUrl.endsWith('/') ? baseUrl.substring(0, baseUrl.length - 1) : baseUrl;
  Uri _uri(String path, [Map<String, String>? query]) => Uri.parse('$_base/api/v1$path').replace(queryParameters: query);

  /// Đường dẫn file đính kèm mở bằng trình duyệt / ứng dụng ngoài.
  Uri fileUri(String id) => Uri.parse('$_base/files/$id').replace(queryParameters: {'access_token': token ?? '', 'inline': 'true'});

  Future<dynamic> _handle(http.Response r) async {
    dynamic body;
    try {
      body = r.bodyBytes.isEmpty ? null : jsonDecode(utf8.decode(r.bodyBytes));
    } on FormatException {
      body = null;
    }
    final message = body is Map && body['message'] != null ? '${body['message']}' : null;
    if (r.statusCode == 401) {
      final hadSession = token != null;
      await logout();
      if (hadSession) onUnauthorized?.call();
      throw ApiException(message ?? tr('Phiên đăng nhập đã hết hạn. Vui lòng đăng nhập lại.'), 401);
    }
    if (r.statusCode >= 400) throw ApiException(message ?? trf('Lỗi máy chủ ({0}).', [r.statusCode]), r.statusCode);
    return body;
  }

  Future<http.Response> _send(Future<http.Response> Function() call) async {
    try {
      return await call().timeout(const Duration(seconds: 25));
    } catch (_) {
      throw ApiException(_offline);
    }
  }

  Future<dynamic> get(String path, [Map<String, String>? query]) async => _handle(await _send(() => http.get(_uri(path, query), headers: authHeaders)));

  Future<dynamic> post(String path, [Object? data]) async =>
      _handle(await _send(() => http.post(_uri(path), headers: {...authHeaders, 'Content-Type': 'application/json'}, body: jsonEncode(data ?? {}))));

  Future<dynamic> uploadImage(String path, Uint8List bytes, String name) async {
    final png = name.toLowerCase().endsWith('.png');
    final req = http.MultipartRequest('POST', path.contains('?') ? Uri.parse('$_base/api/v1$path') : _uri(path))
      ..headers.addAll(authHeaders)
      ..files.add(http.MultipartFile.fromBytes('file', bytes, filename: png ? 'anh.png' : 'anh.jpg', contentType: MediaType('image', png ? 'png' : 'jpeg')));
    return _handle(await _send(() async => http.Response.fromStream(await req.send())));
  }

  /// Ảnh cần đăng nhập (ảnh giao hàng, mã VietQR).
  Future<Uint8List> bytes(String url) async {
    final r = await _send(() => http.get(Uri.parse(url), headers: authHeaders));
    if (r.statusCode >= 400) throw ApiException(tr('Không tải được ảnh.'), r.statusCode);
    return r.bodyBytes;
  }

  String apiUrl(String path) => _uri(path).toString();
  String fileUrl(String id) => '$_base/files/$id?inline=true';

  Future<void> login(String server, String name, String password) async {
    if (!kIsWeb) baseUrl = server.trim();
    token = null;
    final r = await post('/auth/login', {'userName': name.trim(), 'password': password}) as Map;
    token = r['token'] as String;
    user = Map<String, dynamic>.from(r['user'] as Map);
    final p = await SharedPreferences.getInstance();
    await p.setString('baseUrl', baseUrl);
    await p.setString('token', token!);
    await p.setString('user', jsonEncode(user));
  }

  /// Người dùng bấm Đăng xuất: báo máy chủ ghi nhật ký rồi xoá phiên trên máy.
  /// Gọi thẳng (không qua _handle) và bỏ qua mọi lỗi: mất mạng hay token đã hết hạn vẫn đăng xuất được.
  Future<void> signOut() async {
    if (token != null) {
      try {
        await http.post(_uri('/auth/logout'), headers: authHeaders).timeout(const Duration(seconds: 5));
      } catch (_) {}
    }
    await logout();
  }

  Future<void> logout() async {
    token = null;
    user = null;
    final p = await SharedPreferences.getInstance();
    await p.remove('token');
    await p.remove('user');
  }
}

final api = Api.instance;

num numOf(dynamic v) => v is num ? v : num.tryParse('$v') ?? 0;

String _group(String s) {
  final b = StringBuffer();
  for (var i = 0; i < s.length; i++) {
    if (i > 0 && (s.length - i) % 3 == 0) b.write('.');
    b.write(s[i]);
  }
  return b.toString();
}

/// Định dạng tiền Việt: 1.234.000 đ
String money(dynamic v) {
  final n = numOf(v).round();
  return '${n < 0 ? '-' : ''}${_group(n.abs().toString())} đ';
}

/// Số có dấu chấm hàng nghìn, tối đa 2 số lẻ: 1.250,5
String qty(dynamic v) {
  final n = numOf(v);
  final parts = n.abs().toStringAsFixed(2).split('.');
  final frac = parts[1].replaceAll(RegExp(r'0+$'), '');
  return '${n < 0 ? '-' : ''}${_group(parts[0])}${frac.isEmpty ? '' : ',$frac'}';
}

String two(int x) => x.toString().padLeft(2, '0');

/// Giờ Việt Nam từ chuỗi ISO (UTC); ngày không giờ giữ nguyên.
DateTime? vn(dynamic v) {
  if (v == null) return null;
  final s = '$v';
  final d = DateTime.tryParse(s);
  if (d == null) return null;
  return s.contains('T') ? d.toUtc().add(const Duration(hours: 7)) : d;
}

String dmy(dynamic v) {
  final d = vn(v);
  return d == null ? '' : '${two(d.day)}/${two(d.month)}/${d.year}';
}

String hm(dynamic v) {
  final d = vn(v);
  return d == null ? '' : '${two(d.hour)}:${two(d.minute)} ${two(d.day)}/${two(d.month)}';
}

/// Giờ Việt Nam người dùng chọn → ISO UTC gửi máy chủ.
String toUtcIso(DateTime local) => DateTime.utc(local.year, local.month, local.day, local.hour, local.minute).subtract(const Duration(hours: 7)).toIso8601String();
