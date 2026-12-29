import 'package:flutter/foundation.dart';
import 'package:shared_preferences/shared_preferences.dart';

import 'i18n_data.dart';

/// Ngôn ngữ app: 'vi' (mặc định) hoặc 'en'. Chữ trong code viết tiếng Việt, tr() đổi sang tiếng Anh theo từ điển
/// dùng chung với web (tools/i18n). Dữ liệu người dùng nhập (tên khách, địa chỉ, ghi chú) không qua tr() nên giữ nguyên.
final lang = ValueNotifier<String>('vi');

bool get isEn => lang.value == 'en';

Future<void> loadLang() async {
  final p = await SharedPreferences.getInstance();
  lang.value = p.getString('lang') == 'en' ? 'en' : 'vi';
}

Future<void> setLang(String v) async {
  lang.value = v == 'en' ? 'en' : 'vi';
  final p = await SharedPreferences.getInstance();
  await p.setString('lang', lang.value);
}

final List<(RegExp, String)> _patterns = [for (final p in enPatterns) (RegExp(p[0]), p[1])];

String? _lookup(String t) {
  final v = enExact[t];
  if (v != null) return v;
  for (final (re, rep) in _patterns) {
    final m = re.firstMatch(t);
    if (m == null) continue;
    return rep.replaceAllMapped(RegExp(r'\{(t?)(\d)\}'), (x) {
      final g = m.group(int.parse(x.group(2)!)) ?? '';
      return x.group(1) == 't' ? (_lookup(g) ?? g) : g;
    });
  }
  return null;
}

/// Dịch một câu (giữ khoảng trắng đầu cuối). Không có trong từ điển thì giữ nguyên.
String tr(String s) {
  if (!isEn) return s;
  final t = s.trim();
  if (t.isEmpty) return s;
  final v = _lookup(t);
  return v == null ? s : s.replaceFirst(t, v);
}

/// Câu có chỗ trống: trf('Giao xe cho {0} đơn', [n]). Từ điển chứa đúng mẫu có {0}, {1}...
String trf(String template, List<Object?> args) {
  var s = tr(template);
  for (var i = 0; i < args.length; i++) {
    s = s.replaceAll('{$i}', '${args[i] ?? ''}');
  }
  return s;
}
