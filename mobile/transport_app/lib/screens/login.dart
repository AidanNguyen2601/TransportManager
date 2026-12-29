import '../i18n.dart';
import '../widgets.dart';
import 'package:flutter/foundation.dart';
import 'package:flutter/material.dart';

import '../api.dart';
import '../main.dart';

class LoginScreen extends StatefulWidget {
  const LoginScreen({super.key});

  @override
  State<LoginScreen> createState() => _LoginScreenState();
}

class _LoginScreenState extends State<LoginScreen> {
  final _server = TextEditingController(text: api.baseUrl);
  final _name = TextEditingController();
  final _pwd = TextEditingController();
  bool _busy = false, _hide = true;
  String? _error;

  Future<void> _login() async {
    setState(() { _busy = true; _error = null; });
    try {
      await api.login(_server.text, _name.text, _pwd.text);
      if (!mounted) return;
      Navigator.of(context).pushReplacement(MaterialPageRoute(builder: (_) => homeFor()));
    } on ApiException catch (e) {
      if (mounted) setState(() => _error = tr(e.message));
    } finally {
      if (mounted) setState(() => _busy = false);
    }
  }

  @override
  Widget build(BuildContext context) {
    final cs = Theme.of(context).colorScheme;
    return Scaffold(
      body: SafeArea(
        child: Center(
          child: SingleChildScrollView(
            padding: const EdgeInsets.all(24),
            child: ConstrainedBox(
              constraints: const BoxConstraints(maxWidth: 400),
              child: AutofillGroup(
                child: Column(crossAxisAlignment: CrossAxisAlignment.stretch, children: [
                  Icon(Icons.local_shipping, size: 60, color: cs.primary),
                  const SizedBox(height: 8),
                  Text(tr('Vận chuyển'), textAlign: TextAlign.center, style: TextStyle(fontSize: 26, fontWeight: FontWeight.w700)),
                  Text(tr('Dành cho tài xế, khách hàng và quản lý'), textAlign: TextAlign.center),
                  const SizedBox(height: 28),
                  TextField(controller: _name, autofillHints: const [AutofillHints.username], textInputAction: TextInputAction.next, decoration: InputDecoration(labelText: tr('Số điện thoại hoặc tên đăng nhập'), prefixIcon: Icon(Icons.person_outline))),
                  const SizedBox(height: 12),
                  TextField(
                    controller: _pwd,
                    obscureText: _hide,
                    autofillHints: const [AutofillHints.password],
                    onSubmitted: (_) => _login(),
                    decoration: InputDecoration(
                      labelText: tr('Mật khẩu'),
                      prefixIcon: const Icon(Icons.lock_outline),
                      suffixIcon: IconButton(tooltip: _hide ? tr('Hiện mật khẩu') : tr('Ẩn mật khẩu'), icon: Icon(_hide ? Icons.visibility : Icons.visibility_off), onPressed: () => setState(() => _hide = !_hide)),
                    ),
                  ),
                  if (!kIsWeb) ...[
                    const SizedBox(height: 12),
                    TextField(controller: _server, keyboardType: TextInputType.url, decoration: InputDecoration(labelText: tr('Địa chỉ máy chủ'), helperText: 'VD http://192.168.1.10:8180', prefixIcon: Icon(Icons.dns_outlined))),
                  ],
                  if (_error != null) Padding(padding: const EdgeInsets.only(top: 12), child: Text(_error!, style: TextStyle(color: cs.error))),
                  const SizedBox(height: 20),
                  FilledButton(
                    onPressed: _busy ? null : _login,
                    style: FilledButton.styleFrom(minimumSize: const Size.fromHeight(48)),
                    child: _busy ? const SizedBox(width: 20, height: 20, child: CircularProgressIndicator(strokeWidth: 2)) : Text(tr('Đăng nhập')),
                  ),
                  const SizedBox(height: 16),
                  Text(tr('Chưa có tài khoản? Liên hệ công ty vận chuyển để được cấp theo số điện thoại.'), textAlign: TextAlign.center, style: TextStyle(color: Colors.black54, fontSize: 13)),
                  const SizedBox(height: 16),
                  const Center(child: LanguageSwitch()),
                ]),
              ),
            ),
          ),
        ),
      ),
    );
  }
}
