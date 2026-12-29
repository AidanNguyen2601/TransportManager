import '../i18n.dart';
import 'dart:async';

import 'package:flutter/material.dart';

import '../api.dart';
import '../widgets.dart';
import 'customer.dart';
import 'driver.dart';
import 'login.dart';

Future<void> signOut(BuildContext context) async {
  final nav = Navigator.of(context);
  await api.signOut();
  nav.pushAndRemoveUntil(MaterialPageRoute(builder: (_) => const LoginScreen()), (_) => false);
}

class AccountScreen extends StatelessWidget {
  const AccountScreen({super.key});

  @override
  Widget build(BuildContext context) => ListView(padding: const EdgeInsets.all(16), children: [
        Card(
          child: ListTile(
            leading: const CircleAvatar(child: Icon(Icons.person)),
            title: Text('${api.user?['fullName'] ?? ''}', style: const TextStyle(fontWeight: FontWeight.w700)),
            subtitle: Text('${api.user?['userName'] ?? ''} · ${switch (api.kind) { 'Driver' => tr('Tài xế'), 'Customer' => tr('Khách hàng'), _ => tr('Nhân viên') }}'),
          ),
        ),
        const SizedBox(height: 8),
        AsyncBox(
          load: () async => await api.get('/company') as Map,
          builder: (c) => Card(
            child: ListTile(
              leading: const Icon(Icons.support_agent),
              title: Text('${c['name']}'),
              subtitle: Text(trf('Tổng đài {0}', [c['hotline'] ?? '—'])),
              onTap: c['hotline'] == null ? null : () => openUri(context, Uri(scheme: 'tel', path: '${c['hotline']}'.replaceAll(' ', ''))),
            ),
          ),
        ),
        const SizedBox(height: 8),
        Card(
          child: Column(children: [
            ListTile(leading: const Icon(Icons.language), title: Text(tr('Ngôn ngữ')), trailing: const LanguageSwitch()),
            ListTile(leading: const Icon(Icons.lock_reset), title: Text(tr('Đổi mật khẩu')), trailing: const Icon(Icons.chevron_right), onTap: () => go(context, const ChangePasswordScreen())),
            const Divider(height: 1),
            ListTile(leading: const Icon(Icons.logout), title: Text(tr('Đăng xuất')), onTap: () => signOut(context)),
          ]),
        ),
      ]);
}

/// Khối nhỏ tải riêng, không làm hỏng cả trang khi lỗi.
class AsyncBox extends StatefulWidget {
  const AsyncBox({super.key, required this.load, required this.builder});
  final Future<Map> Function() load;
  final Widget Function(Map data) builder;

  @override
  State<AsyncBox> createState() => _AsyncBoxState();
}

class _AsyncBoxState extends State<AsyncBox> {
  late final Future<Map> _f = widget.load();

  @override
  Widget build(BuildContext context) => FutureBuilder<Map>(future: _f, builder: (_, s) => s.data == null ? const SizedBox.shrink() : widget.builder(s.data!));
}

class ChangePasswordScreen extends StatefulWidget {
  const ChangePasswordScreen({super.key, this.firstLogin = false});
  final bool firstLogin;

  @override
  State<ChangePasswordScreen> createState() => _ChangePasswordScreenState();
}

class _ChangePasswordScreenState extends State<ChangePasswordScreen> {
  final _old = TextEditingController(), _new = TextEditingController(), _again = TextEditingController();

  Future<void> _save() async {
    if (_new.text != _again.text) {
      ScaffoldMessenger.of(context).showSnackBar(SnackBar(content: Text(tr('Hai lần nhập mật khẩu mới không giống nhau.'))));
      return;
    }
    final ok = await runAction(context, () => api.post('/me/password', {'currentPassword': _old.text, 'newPassword': _new.text}), success: tr('Đã đổi mật khẩu. Đăng nhập lại bằng mật khẩu mới.'));
    if (ok && mounted) await signOut(context);
  }

  @override
  Widget build(BuildContext context) => Scaffold(
        appBar: AppBar(title: Text(tr('Đổi mật khẩu'))),
        body: ListView(padding: const EdgeInsets.all(16), children: [
          if (widget.firstLogin) Padding(padding: EdgeInsets.only(bottom: 16), child: Text(tr('Lần đăng nhập đầu tiên: đặt mật khẩu mới để tiếp tục.'))),
          TextField(controller: _old, obscureText: true, decoration: InputDecoration(labelText: tr('Mật khẩu hiện tại'))),
          const SizedBox(height: 12),
          TextField(controller: _new, obscureText: true, decoration: InputDecoration(labelText: tr('Mật khẩu mới'), helperText: tr('Từ 8 ký tự, có chữ và số'))),
          const SizedBox(height: 12),
          TextField(controller: _again, obscureText: true, decoration: InputDecoration(labelText: tr('Nhập lại mật khẩu mới'))),
          const SizedBox(height: 20),
          BusyButton(label: tr('Lưu mật khẩu'), onPressed: _save),
        ]),
      );
}

/// Chuông thông báo có số chưa đọc, dùng ở thanh trên của mọi vai trò.
class BellButton extends StatefulWidget {
  const BellButton({super.key});

  @override
  State<BellButton> createState() => _BellButtonState();
}

class _BellButtonState extends State<BellButton> {
  int _n = 0;
  Timer? _timer;

  @override
  void initState() {
    super.initState();
    _load();
    _timer = Timer.periodic(const Duration(minutes: 1), (_) => _load());
  }

  @override
  void dispose() {
    _timer?.cancel();
    super.dispose();
  }

  Future<void> _load() async {
    if (api.token == null) return;
    try {
      final r = await api.get('/notifications/unread-count') as Map;
      if (mounted) setState(() => _n = numOf(r['count']).toInt());
    } catch (_) {}
  }

  @override
  Widget build(BuildContext context) => IconButton(
        tooltip: tr('Thông báo'),
        icon: Badge(isLabelVisible: _n > 0, label: Text('$_n'), child: const Icon(Icons.notifications_outlined)),
        onPressed: () async {
          await go(context, const NotificationsScreen());
          await _load();
        },
      );
}

class NotificationsScreen extends StatelessWidget {
  const NotificationsScreen({super.key});

  Future<void> _open(BuildContext context, Map n, Future<void> Function() reload) async {
    try {
      await api.post('/notifications/${n['id']}/read');
    } catch (_) {}
    final link = '${n['link'] ?? ''}';
    if (context.mounted && link.startsWith('app://')) {
      final parts = link.substring(6).split('/');
      if (parts.length == 2) {
        final screen = switch (parts[0]) {
          'order' when api.kind == 'Customer' => CustomerOrderScreen(id: parts[1]),
          'quote' when api.kind == 'Customer' => QuoteScreen(id: parts[1]),
          'statement' when api.kind == 'Customer' => StatementScreen(id: parts[1]),
          'trip' when api.kind == 'Driver' => DriverTripScreen(id: parts[1]),
          _ => null,
        };
        if (screen != null) await go(context, screen);
      }
    }
    await reload();
  }

  @override
  Widget build(BuildContext context) => Scaffold(
        appBar: AppBar(title: Text(tr('Thông báo'))),
        body: AsyncView<Map>(
          load: () async => await api.get('/notifications') as Map,
          builder: (context, d, reload) {
            final items = (d['items'] as List).cast<Map>();
            if (items.isEmpty) return EmptyState(tr('Chưa có thông báo.'), icon: Icons.notifications_none);
            return ListView(children: [
              Align(
                alignment: Alignment.centerRight,
                child: TextButton(onPressed: () async { if (await runAction(context, () => api.post('/notifications/read-all'))) await reload(); }, child: Text(tr('Đánh dấu đã đọc tất cả'))),
              ),
              for (final n in items)
                ListTile(
                  tileColor: n['isRead'] == true ? null : const Color(0xFFE8F1FB),
                  title: Text('${n['title']}', style: TextStyle(fontWeight: n['isRead'] == true ? FontWeight.w400 : FontWeight.w700)),
                  subtitle: Text('${n['message']}\n${hm(n['createdAt'])}'),
                  isThreeLine: true,
                  onTap: () => _open(context, n, reload),
                ),
            ]);
          },
        ),
      );
}
