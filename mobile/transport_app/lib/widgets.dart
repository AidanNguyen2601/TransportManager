import 'i18n.dart';
import 'dart:typed_data';

import 'package:flutter/material.dart';
import 'package:geolocator/geolocator.dart';
import 'package:image_picker/image_picker.dart';
import 'package:url_launcher/url_launcher.dart';

import 'api.dart';

/// Tải dữ liệu bằng Future, có vòng chờ, báo lỗi + thử lại, kéo để làm mới.
class AsyncView<T> extends StatefulWidget {
  const AsyncView({super.key, required this.load, required this.builder});
  final Future<T> Function() load;
  final Widget Function(BuildContext context, T data, Future<void> Function() reload) builder;

  @override
  State<AsyncView<T>> createState() => _AsyncViewState<T>();
}

class _AsyncViewState<T> extends State<AsyncView<T>> {
  T? _data;
  Object? _error;
  bool _loading = true;

  @override
  void initState() {
    super.initState();
    _reload();
  }

  Future<void> _reload() async {
    try {
      final d = await widget.load();
      if (mounted) setState(() { _data = d; _error = null; _loading = false; });
    } catch (e) {
      if (!mounted) return;
      if (_data != null) ScaffoldMessenger.of(context).showSnackBar(SnackBar(content: Text('$e')));
      setState(() { _error = e; _loading = false; });
    }
  }

  @override
  Widget build(BuildContext context) {
    final d = _data;
    if (d != null) return RefreshIndicator(onRefresh: _reload, child: widget.builder(context, d, _reload));
    if (_loading) return const Center(child: CircularProgressIndicator());
    return Center(
      child: Padding(
        padding: const EdgeInsets.all(24),
        child: Column(mainAxisSize: MainAxisSize.min, children: [
          const Icon(Icons.cloud_off, size: 48, color: Colors.grey),
          const SizedBox(height: 12),
          Text('$_error', textAlign: TextAlign.center),
          const SizedBox(height: 12),
          FilledButton.tonal(onPressed: () { setState(() => _loading = true); _reload(); }, child: Text(tr('Thử lại'))),
        ]),
      ),
    );
  }
}

class EmptyState extends StatelessWidget {
  const EmptyState(this.text, {super.key, this.icon = Icons.inbox_outlined});
  final String text;
  final IconData icon;

  @override
  Widget build(BuildContext context) => ListView(children: [
        const SizedBox(height: 80),
        Icon(icon, size: 56, color: Colors.grey),
        const SizedBox(height: 12),
        Text(text, textAlign: TextAlign.center, style: const TextStyle(color: Colors.grey)),
      ]);
}

class Tag extends StatelessWidget {
  const Tag(this.text, this.color, {super.key});
  final String text;
  final Color color;

  @override
  Widget build(BuildContext context) => Container(
        padding: const EdgeInsets.symmetric(horizontal: 8, vertical: 3),
        decoration: BoxDecoration(color: color.withValues(alpha: .12), borderRadius: BorderRadius.circular(12)),
        child: Text(text, style: TextStyle(color: color, fontSize: 12, fontWeight: FontWeight.w600)),
      );
}

/// Dòng nhãn - giá trị; bỏ qua khi không có giá trị.
class InfoRow extends StatelessWidget {
  const InfoRow(this.label, this.value, {super.key, this.strong = false});
  final String label;
  final String? value;
  final bool strong;

  @override
  Widget build(BuildContext context) {
    final v = value;
    if (v == null || v.trim().isEmpty) return const SizedBox.shrink();
    return Padding(
      padding: const EdgeInsets.symmetric(vertical: 4),
      child: Row(crossAxisAlignment: CrossAxisAlignment.start, children: [
        SizedBox(width: 116, child: Text(label, style: const TextStyle(color: Colors.black54))),
        Expanded(child: Text(v, style: TextStyle(fontWeight: strong ? FontWeight.w700 : FontWeight.w400))),
      ]),
    );
  }
}

class Section extends StatelessWidget {
  const Section(this.title, {super.key, required this.children, this.action});
  final String title;
  final List<Widget> children;
  final Widget? action;

  @override
  Widget build(BuildContext context) => Card(
        margin: const EdgeInsets.only(bottom: 12),
        child: Padding(
          padding: const EdgeInsets.all(14),
          child: Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
            Row(children: [Expanded(child: Text(title, style: const TextStyle(fontWeight: FontWeight.w700, fontSize: 15))), ?action]),
            const SizedBox(height: 6),
            ...children,
          ]),
        ),
      );
}

/// Ô số liệu ở trang chủ.
class Stat extends StatelessWidget {
  const Stat(this.value, this.label, {super.key, this.color, this.onTap});
  final String value;
  final String label;
  final Color? color;
  final VoidCallback? onTap;

  @override
  Widget build(BuildContext context) => Card(
        margin: EdgeInsets.zero,
        child: InkWell(
          onTap: onTap,
          borderRadius: BorderRadius.circular(12),
          child: Padding(
            padding: EdgeInsets.all(12),
            child: Column(crossAxisAlignment: CrossAxisAlignment.start, mainAxisAlignment: MainAxisAlignment.center, children: [
              FittedBox(fit: BoxFit.scaleDown, child: Text(value, maxLines: 1, style: TextStyle(fontSize: 21, fontWeight: FontWeight.w700, color: color ?? Theme.of(context).colorScheme.primary))),
              SizedBox(height: 2),
              Text(label, maxLines: 2, overflow: TextOverflow.ellipsis, style: TextStyle(fontSize: 12, color: Colors.black54)),
            ]),
          ),
        ),
      );
}

class StatGrid extends StatelessWidget {
  const StatGrid({super.key, required this.children});
  final List<Widget> children;

  @override
  Widget build(BuildContext context) => GridView(
        shrinkWrap: true,
        physics: NeverScrollableScrollPhysics(),
        gridDelegate: SliverGridDelegateWithMaxCrossAxisExtent(maxCrossAxisExtent: 230, mainAxisExtent: 86, crossAxisSpacing: 10, mainAxisSpacing: 10),
        children: children,
      );
}

/// Chạy thao tác, báo lỗi / thành công bằng SnackBar. Trả về true nếu thành công.
Future<bool> runAction(BuildContext context, Future<void> Function() action, {String? success}) async {
  final messenger = ScaffoldMessenger.of(context);
  try {
    await action();
    if (success != null) messenger.showSnackBar(SnackBar(content: Text(success)));
    return true;
  } catch (e) {
    messenger.showSnackBar(SnackBar(content: Text(e is ApiException ? tr(e.message) : trf('Có lỗi: {0}', [e])), backgroundColor: Colors.red.shade700));
    return false;
  }
}

Future<bool> confirmDialog(BuildContext context, String message, {String? yes}) async =>
    await showDialog<bool>(
      context: context,
      builder: (c) => AlertDialog(
        content: Text(message),
        actions: [
          TextButton(onPressed: () => Navigator.pop(c, false), child: Text(tr('Huỷ'))),
          FilledButton(onPressed: () => Navigator.pop(c, true), child: Text(yes ?? tr('Đồng ý'))),
        ],
      ),
    ) ==
    true;

/// Hộp nhập một dòng. Trả về null nếu huỷ.
Future<String?> promptDialog(BuildContext context, String title, String label, {String? yes, bool number = false, String? initial}) {
  final c = TextEditingController(text: initial);
  return showDialog<String>(
    context: context,
    builder: (ctx) => AlertDialog(
      title: Text(title),
      content: TextField(controller: c, autofocus: true, keyboardType: number ? TextInputType.number : TextInputType.text, decoration: InputDecoration(labelText: label)),
      actions: [
        TextButton(onPressed: () => Navigator.pop(ctx), child: Text(tr('Huỷ'))),
        FilledButton(onPressed: () => Navigator.pop(ctx, c.text.trim()), child: Text(yes ?? tr('Gửi'))),
      ],
    ),
  );
}

/// Nút bấm có vòng chờ, không cho bấm hai lần.
class BusyButton extends StatefulWidget {
  const BusyButton({super.key, required this.label, required this.onPressed, this.icon, this.tonal = false});
  final String label;
  final IconData? icon;
  final bool tonal;
  final Future<void> Function()? onPressed;

  @override
  State<BusyButton> createState() => _BusyButtonState();
}

class _BusyButtonState extends State<BusyButton> {
  bool _busy = false;

  Future<void> _tap() async {
    setState(() => _busy = true);
    try {
      await widget.onPressed!();
    } finally {
      if (mounted) setState(() => _busy = false);
    }
  }

  @override
  Widget build(BuildContext context) {
    final style = FilledButton.styleFrom(minimumSize: const Size.fromHeight(48));
    final child = _busy
        ? const SizedBox(width: 20, height: 20, child: CircularProgressIndicator(strokeWidth: 2))
        : Row(mainAxisSize: MainAxisSize.min, children: [
            if (widget.icon != null) Padding(padding: const EdgeInsets.only(right: 8), child: Icon(widget.icon, size: 20)),
            Flexible(child: Text(widget.label, textAlign: TextAlign.center)),
          ]);
    final tap = _busy || widget.onPressed == null ? null : _tap;
    return widget.tonal ? FilledButton.tonal(onPressed: tap, style: style, child: child) : FilledButton(onPressed: tap, style: style, child: child);
  }
}

/// Ảnh từ máy chủ cần đăng nhập.
class AuthImage extends StatefulWidget {
  const AuthImage(this.url, {super.key, this.size = 96, this.fit = BoxFit.cover});
  final String url;
  final double size;
  final BoxFit fit;

  @override
  State<AuthImage> createState() => _AuthImageState();
}

class _AuthImageState extends State<AuthImage> {
  late final Future<Uint8List> _bytes = api.bytes(widget.url);

  @override
  Widget build(BuildContext context) => FutureBuilder<Uint8List>(
        future: _bytes,
        builder: (context, s) {
          final data = s.data;
          return SizedBox(
            width: widget.size,
            height: widget.size,
            child: data != null
                ? Image.memory(data, fit: widget.fit, errorBuilder: (_, _, _) => const Icon(Icons.broken_image_outlined, color: Colors.grey))
                : Center(child: s.hasError ? const Icon(Icons.broken_image_outlined, color: Colors.grey) : const CircularProgressIndicator(strokeWidth: 2)),
          );
        },
      );
}

/// Ảnh nhỏ, chạm để xem lớn.
class Thumb extends StatelessWidget {
  const Thumb(this.fileId, {super.key});
  final String fileId;

  @override
  Widget build(BuildContext context) => InkWell(
        onTap: () => showDialog<void>(
          context: context,
          builder: (c) => Dialog(child: InteractiveViewer(child: AuthImage(api.fileUrl(fileId), size: 520, fit: BoxFit.contain))),
        ),
        child: ClipRRect(borderRadius: BorderRadius.circular(8), child: AuthImage(api.fileUrl(fileId))),
      );
}

/// Chụp hoặc chọn ảnh, trả về null nếu huỷ.
Future<(Uint8List, String)?> pickPhoto(BuildContext context) async {
  final source = await showModalBottomSheet<ImageSource>(
    context: context,
    builder: (c) => SafeArea(
      child: Wrap(children: [
        ListTile(leading: const Icon(Icons.photo_camera), title: Text(tr('Chụp ảnh')), onTap: () => Navigator.pop(c, ImageSource.camera)),
        ListTile(leading: const Icon(Icons.photo_library), title: Text(tr('Chọn từ thư viện')), onTap: () => Navigator.pop(c, ImageSource.gallery)),
      ]),
    ),
  );
  if (source == null) return null;
  final x = await ImagePicker().pickImage(source: source, maxWidth: 1600, imageQuality: 75);
  if (x == null) return null;
  return (await x.readAsBytes(), x.name);
}

/// Vị trí hiện tại; trả về null khi chưa cấp quyền hoặc trình duyệt không cho (bản web cần HTTPS).
Future<Position?> currentPosition() async {
  try {
    var p = await Geolocator.checkPermission();
    if (p == LocationPermission.denied) p = await Geolocator.requestPermission();
    if (p == LocationPermission.denied || p == LocationPermission.deniedForever) return null;
    return await Geolocator.getCurrentPosition().timeout(const Duration(seconds: 8));
  } catch (_) {
    return null;
  }
}

Future<void> openUri(BuildContext context, Uri uri) async {
  final messenger = ScaffoldMessenger.of(context);
  try {
    if (await launchUrl(uri, mode: LaunchMode.externalApplication)) return;
  } catch (_) {}
  messenger.showSnackBar(SnackBar(content: Text(tr('Không mở được liên kết trên thiết bị này.'))));
}

Uri mapUri(String address) => Uri.https('www.google.com', '/maps/dir/', {'api': '1', 'destination': address});
Uri mapPoint(dynamic lat, dynamic lng) => Uri.https('www.google.com', '/maps/search/', {'api': '1', 'query': '$lat,$lng'});

Future<T?> go<T>(BuildContext context, Widget screen) => Navigator.of(context).push<T>(MaterialPageRoute(builder: (_) => screen));

/// Chọn ngày rồi giờ.
Future<DateTime?> pickDateTime(BuildContext context, DateTime initial) async {
  final now = DateTime.now();
  final d = await showDatePicker(context: context, initialDate: initial, firstDate: now.subtract(const Duration(days: 1)), lastDate: now.add(const Duration(days: 365)));
  if (d == null || !context.mounted) return null;
  final t = await showTimePicker(context: context, initialTime: TimeOfDay.fromDateTime(initial));
  return t == null ? null : DateTime(d.year, d.month, d.day, t.hour, t.minute);
}

class DateTimeField extends StatelessWidget {
  const DateTimeField({super.key, required this.label, required this.value, required this.onChanged});
  final String label;
  final DateTime? value;
  final ValueChanged<DateTime> onChanged;

  @override
  Widget build(BuildContext context) {
    final v = value;
    return InkWell(
      onTap: () async {
        final d = await pickDateTime(context, v ?? DateTime.now().add(const Duration(hours: 2)));
        if (d != null) onChanged(d);
      },
      child: InputDecorator(
        isEmpty: v == null,
        decoration: InputDecoration(labelText: label, suffixIcon: const Icon(Icons.event)),
        child: v == null ? null : Text('${two(v.hour)}:${two(v.minute)}  ${two(v.day)}/${two(v.month)}/${v.year}'),
      ),
    );
  }
}

/// Chọn ngôn ngữ app. Đổi thì app mở lại màn hình chính (xem main.dart) để mọi chữ đổi ngay.
class LanguageSwitch extends StatelessWidget {
  const LanguageSwitch({super.key});

  @override
  Widget build(BuildContext context) => SegmentedButton<String>(
        segments: const [ButtonSegment(value: 'vi', label: Text('Tiếng Việt')), ButtonSegment(value: 'en', label: Text('English'))],
        selected: {lang.value},
        showSelectedIcon: false,
        onSelectionChanged: (s) => setLang(s.first),
      );
}
