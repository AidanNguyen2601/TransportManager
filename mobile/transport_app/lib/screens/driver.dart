import '../i18n.dart';
import 'dart:async';
import 'dart:typed_data';
import 'dart:ui' as ui;

import 'package:flutter/material.dart';
import 'package:flutter/rendering.dart';

import '../api.dart';
import '../labels.dart';
import '../widgets.dart';
import 'account.dart';

/// Tài xế: chuyến được giao, chuyến đã chạy, tài khoản.
class DriverHome extends StatefulWidget {
  const DriverHome({super.key});

  @override
  State<DriverHome> createState() => _DriverHomeState();
}

class _DriverHomeState extends State<DriverHome> {
  int _tab = 0;

  @override
  Widget build(BuildContext context) => Scaffold(
        appBar: AppBar(title: Text([tr('Chuyến của tôi'), tr('Đã chạy'), tr('Tài khoản')][_tab]), actions: const [BellButton()]),
        body: switch (_tab) {
          0 => const _TripList(key: ValueKey('open'), done: false),
          1 => _TripList(key: ValueKey('done'), done: true),
          _ => AccountScreen(),
        },
        bottomNavigationBar: NavigationBar(
          selectedIndex: _tab,
          onDestinationSelected: (i) => setState(() => _tab = i),
          destinations: [
            NavigationDestination(icon: Icon(Icons.local_shipping_outlined), selectedIcon: Icon(Icons.local_shipping), label: tr('Chuyến')),
            NavigationDestination(icon: Icon(Icons.history), label: tr('Đã chạy')),
            NavigationDestination(icon: Icon(Icons.person_outline), label: tr('Tài khoản')),
          ],
        ),
      );
}

class _TripList extends StatelessWidget {
  const _TripList({super.key, required this.done});
  final bool done;

  @override
  Widget build(BuildContext context) => AsyncView<Map>(
        load: () async => await api.get('/driver/trips', {'done': '$done'}) as Map,
        builder: (context, d, reload) {
          final items = (d['items'] as List).cast<Map>();
          if (items.isEmpty) return EmptyState(done ? tr('Chưa có chuyến hoàn thành.') : tr('Chưa có chuyến nào được giao.'), icon: Icons.local_shipping_outlined);
          return ListView(padding: const EdgeInsets.all(12), children: [
            for (final t in items)
              TripCard(t, onTap: () async {
                await go(context, DriverTripScreen(id: '${t['id']}'));
                await reload();
              }),
          ]);
        },
      );
}

/// Thẻ chuyến, dùng cho cả tài xế và quản lý.
class TripCard extends StatelessWidget {
  const TripCard(this.t, {super.key, required this.onTap});
  final Map t;
  final VoidCallback onTap;

  @override
  Widget build(BuildContext context) {
    final (label, color) = tripStatus(t['status']);
    final stops = numOf(t['stops']).toInt(), done = numOf(t['doneStops']).toInt();
    return Card(
      margin: const EdgeInsets.only(bottom: 10),
      child: InkWell(
        borderRadius: BorderRadius.circular(12),
        onTap: onTap,
        child: Padding(
          padding: const EdgeInsets.all(14),
          child: Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
            Row(children: [Expanded(child: Text('${t['code']}', style: const TextStyle(fontWeight: FontWeight.w700, fontSize: 16))), Tag(label, color)]),
            const SizedBox(height: 4),
            Text('${t['plate'] ?? tr('Chưa giao xe')}${t['driverName'] == null ? '' : ' · ${t['driverName']}'}'),
            Text('${hm(t['plannedStart'])} → ${hm(t['plannedEnd'])} · ${qty(t['grossKg'])} kg', style: const TextStyle(color: Colors.black54)),
            Text('${t['orderCodes']}', style: const TextStyle(color: Colors.black54, fontSize: 13)),
            const SizedBox(height: 8),
            LinearProgressIndicator(value: stops == 0 ? 0 : done / stops, minHeight: 6, borderRadius: BorderRadius.circular(3)),
            const SizedBox(height: 4),
            Text(trf('{0}/{1} điểm dừng', [done, stops]), style: const TextStyle(fontSize: 12, color: Colors.black54)),
          ]),
        ),
      ),
    );
  }
}

class DriverTripScreen extends StatefulWidget {
  const DriverTripScreen({super.key, required this.id});
  final String id;

  @override
  State<DriverTripScreen> createState() => _DriverTripScreenState();
}

class _DriverTripScreenState extends State<DriverTripScreen> {
  int _v = 0;
  Timer? _gps;

  void _refresh() => setState(() => _v++);

  @override
  void dispose() {
    _gps?.cancel();
    super.dispose();
  }

  /// Khi chuyến đang chạy và mở màn hình này: gửi vị trí 2 phút một lần.
  void _track(bool running) {
    if (!running) {
      _gps?.cancel();
      _gps = null;
    } else {
      _gps ??= Timer.periodic(const Duration(minutes: 2), (_) => _sendPosition());
    }
  }

  Future<void> _sendPosition() async {
    final p = await currentPosition();
    if (p == null) return;
    try {
      await api.post('/driver/trips/${widget.id}/position', {'lat': p.latitude, 'lng': p.longitude});
    } catch (_) {}
  }

  Future<void> _start(Map t) async {
    int? km;
    if (t['ownVehicle'] == true) {
      final s = await promptDialog(context, tr('Bắt đầu chuyến'), tr('Số km trên đồng hồ'), yes: tr('Bắt đầu'), number: true);
      if (s == null || !mounted) return;
      km = int.tryParse(s.replaceAll('.', ''));
      if (km == null) {
        ScaffoldMessenger.of(context).showSnackBar(SnackBar(content: Text(tr('Nhập số km bằng chữ số.'))));
        return;
      }
    }
    final p = await currentPosition();
    if (!mounted) return;
    if (await runAction(context, () => api.post('/driver/trips/${widget.id}/start', {'odometer': km, 'lat': p?.latitude, 'lng': p?.longitude}), success: tr('Chuyến đã bắt đầu'))) _refresh();
  }

  Future<void> _arrive(Map s) async {
    final p = await currentPosition();
    if (!mounted) return;
    if (await runAction(context, () => api.post('/driver/stops/${s['id']}/arrive', {'lat': p?.latitude, 'lng': p?.longitude}), success: tr('Đã ghi giờ đến'))) _refresh();
  }

  Future<void> _complete(Map s) async {
    if (s['kind'] == 'Delivery') {
      if (await go<bool>(context, DeliveryScreen(stop: s)) == true) _refresh();
      return;
    }
    if (!await confirmDialog(context, trf('Đã lấy đủ {0} kiện của đơn {1}?', [s['packages'], s['orderCode']]), yes: tr('Đã lấy hàng'))) return;
    final p = await currentPosition();
    if (!mounted) return;
    if (await runAction(context, () => api.post('/driver/stops/${s['id']}/complete', {'lat': p?.latitude, 'lng': p?.longitude}), success: tr('Đã lấy hàng'))) _refresh();
  }

  Future<void> _fail(Map s) async {
    final r = await promptDialog(context, s['kind'] == 'Pickup' ? tr('Không lấy được hàng') : tr('Không giao được hàng'), tr('Lý do'));
    if (r == null || r.isEmpty || !mounted) return;
    final p = await currentPosition();
    if (!mounted) return;
    if (await runAction(context, () => api.post('/driver/stops/${s['id']}/fail', {'reason': r, 'lat': p?.latitude, 'lng': p?.longitude}), success: tr('Đã báo điều phối'))) _refresh();
  }

  Future<void> _endKm(Map t) async {
    final s = await promptDialog(context, tr('Số km kết thúc'), tr('Số km trên đồng hồ'), yes: tr('Lưu'), number: true);
    final km = int.tryParse((s ?? '').replaceAll('.', ''));
    if (km == null || !mounted) return;
    if (await runAction(context, () => api.post('/driver/trips/${widget.id}/odometer', {'km': km}), success: tr('Đã lưu'))) _refresh();
  }

  @override
  Widget build(BuildContext context) => Scaffold(
        appBar: AppBar(title: Text(tr('Chi tiết chuyến'))),
        body: AsyncView<Map>(
          key: ValueKey(_v),
          load: () async {
            final t = await api.get('/driver/trips/${widget.id}') as Map;
            _track(t['status'] == 'InProgress');
            return t;
          },
          builder: (context, t, reload) {
            final (label, color) = tripStatus(t['status']);
            final stops = (t['stops'] as List).cast<Map>();
            final running = t['status'] == 'InProgress';
            return ListView(padding: const EdgeInsets.all(12), children: [
              Section('${t['code']}', action: Tag(label, color), children: [
                InfoRow('Xe', '${t['plate'] ?? ''} ${t['vehicleType'] ?? ''}'),
                InfoRow(tr('Thời gian'), '${hm(t['plannedStart'])} → ${hm(t['plannedEnd'])}'),
                InfoRow(tr('Hàng'), '${qty(t['grossKg'])} kg · ${qty(t['cbm'])} m³'),
                InfoRow(tr('Ghi chú'), t['note'] as String?, strong: true),
                if (t['status'] == 'Assigned') Padding(padding: const EdgeInsets.only(top: 10), child: BusyButton(label: tr('Bắt đầu chuyến'), icon: Icons.play_arrow, onPressed: () => _start(t))),
                if (t['status'] == 'Completed' && t['ownVehicle'] == true && t['endOdometer'] == null)
                  Padding(padding: const EdgeInsets.only(top: 10), child: BusyButton(label: tr('Nhập số km kết thúc'), icon: Icons.speed, onPressed: () => _endKm(t))),
              ]),
              for (final s in stops) _stopCard(s, running),
              Section(
                tr('Chi phí dọc đường'),
                action: t['status'] == 'Completed' || running || t['status'] == 'Assigned'
                    ? TextButton.icon(onPressed: () async { if (await go<bool>(context, ExpenseScreen(tripId: widget.id)) == true) _refresh(); }, icon: const Icon(Icons.add), label: Text(tr('Thêm')))
                    : null,
                children: [
                  if ((t['expenses'] as List).isEmpty) Text(tr('Chưa ghi khoản nào.'), style: TextStyle(color: Colors.black54)),
                  for (final e in (t['expenses'] as List).cast<Map>())
                    ListTile(
                      contentPadding: EdgeInsets.zero,
                      dense: true,
                      title: Text('${e['typeName'] ?? tr('Khác')} · ${money(e['amount'])}'),
                      subtitle: Text([e['note'], e['rejectReason']].where((x) => x != null).join(tr(' · '))),
                      trailing: Tag(expenseStatus(e['status']).$1, expenseStatus(e['status']).$2),
                    ),
                  if (t['ownVehicle'] == true && running)
                    Padding(padding: const EdgeInsets.only(top: 6), child: OutlinedButton.icon(onPressed: () async { if (await go<bool>(context, FuelScreen(tripId: widget.id)) == true) _refresh(); }, icon: const Icon(Icons.local_gas_station), label: Text(tr('Ghi đổ dầu')))),
                ],
              ),
            ]);
          },
        ),
      );

  Widget _stopCard(Map s, bool running) {
    final (label, color) = stopStatus(s['status']);
    final pickup = s['kind'] == 'Pickup';
    final open = s['status'] == 'Pending' || s['status'] == 'Arrived';
    final phone = '${s['phone'] ?? ''}';
    return Section(
      '${s['seq']}. ${pickup ? tr('Lấy hàng') : s['isFinal'] == true ? tr('Giao hàng') : tr('Hạ tại cảng / sân bay')}',
      action: Tag(label, color),
      children: [
        Text('${s['place']}', style: const TextStyle(fontSize: 15, fontWeight: FontWeight.w600)),
        const SizedBox(height: 4),
        Text(trf('Đơn {0} · {1}, {2} kiện, {3} kg', [s['orderCode'], s['cargo'], s['packages'], qty(s['grossKg'])]), style: const TextStyle(color: Colors.black54)),
        InfoRow(tr('Liên hệ'), [s['contact'], s['phone']].where((x) => x != null).join(tr(' · '))),
        InfoRow(tr('Người nhận'), s['receiverName'] as String?),
        InfoRow(tr('Lý do'), s['failReason'] as String?),
        InfoRow(tr('Lúc'), s['doneAt'] == null ? null : hm(s['doneAt'])),
        if (open)
          Wrap(spacing: 8, children: [
            OutlinedButton.icon(onPressed: () => openUri(context, mapUri('${s['place']}')), icon: const Icon(Icons.directions), label: Text(tr('Chỉ đường'))),
            if (phone.isNotEmpty) OutlinedButton.icon(onPressed: () => openUri(context, Uri(scheme: 'tel', path: phone.replaceAll(' ', ''))), icon: const Icon(Icons.call), label: Text(tr('Gọi'))),
          ]),
        if (open && running) ...[
          const SizedBox(height: 10),
          if (s['status'] == 'Pending') BusyButton(label: tr('Đã đến nơi'), icon: Icons.place, tonal: true, onPressed: () => _arrive(s)),
          if (s['status'] == 'Pending') const SizedBox(height: 8),
          BusyButton(label: pickup ? tr('Đã lấy hàng') : tr('Hoàn thành giao hàng'), icon: Icons.check, onPressed: () => _complete(s)),
          Center(child: TextButton(onPressed: () => _fail(s), child: Text(pickup ? tr('Không lấy được hàng') : tr('Không giao được'), style: TextStyle(color: Colors.red.shade700)))),
        ],
      ],
    );
  }
}

/// Giao hàng: tên người nhận, ảnh, chữ ký.
class DeliveryScreen extends StatefulWidget {
  const DeliveryScreen({super.key, required this.stop});
  final Map stop;

  @override
  State<DeliveryScreen> createState() => _DeliveryScreenState();
}

class _DeliveryScreenState extends State<DeliveryScreen> {
  late final _name = TextEditingController(text: '${widget.stop['contact'] ?? ''}');
  final _note = TextEditingController();
  final _sign = SignatureController();
  final List<(Uint8List, String)> _photos = [];
  bool _photosSent = false, _signSent = false;

  Future<void> _submit() async {
    final messenger = ScaffoldMessenger.of(context);
    if (_name.text.trim().isEmpty) {
      messenger.showSnackBar(SnackBar(content: Text(tr('Nhập tên người nhận.'))));
      return;
    }
    if (_photos.isEmpty && !_photosSent && _sign.isEmpty) {
      messenger.showSnackBar(SnackBar(content: Text(tr('Chụp ít nhất một ảnh hoặc lấy chữ ký người nhận.'))));
      return;
    }
    final id = widget.stop['id'];
    final signature = _sign.isEmpty || _signSent ? null : await _sign.toPng();
    final p = await currentPosition();
    if (!mounted) return;
    // gửi lại sau khi mất mạng thì không tải trùng ảnh đã lên
    final ok = await runAction(context, () async {
      while (_photos.isNotEmpty) {
        final (bytes, name) = _photos.first;
        await api.uploadImage('/driver/stops/$id/photos', bytes, name);
        _photos.removeAt(0);
        _photosSent = true;
      }
      if (signature != null) {
        await api.uploadImage('/driver/stops/$id/photos?kind=signature', signature, 'chuky.png');
        _signSent = true;
      }
      await api.post('/driver/stops/$id/complete', {'receiverName': _name.text.trim(), 'note': _note.text.trim(), 'lat': p?.latitude, 'lng': p?.longitude});
    }, success: tr('Đã giao hàng'));
    if (!mounted) return;
    if (ok) {
      Navigator.of(context).pop(true);
    } else {
      setState(() {});
    }
  }

  @override
  Widget build(BuildContext context) => Scaffold(
        appBar: AppBar(title: Text(trf('Giao đơn {0}', [widget.stop['orderCode']]))),
        body: ListView(padding: const EdgeInsets.all(16), children: [
          TextField(controller: _name, decoration: InputDecoration(labelText: tr('Tên người nhận'))),
          const SizedBox(height: 16),
          Row(children: [
            Expanded(child: Text(tr('Ảnh giao hàng'), style: TextStyle(fontWeight: FontWeight.w700))),
            TextButton.icon(
              onPressed: () async {
                final x = await pickPhoto(context);
                if (x != null && mounted) setState(() => _photos.add(x));
              },
              icon: const Icon(Icons.add_a_photo),
              label: Text(tr('Thêm ảnh')),
            ),
          ]),
          if (_photos.isEmpty) Text(_photosSent ? tr('Ảnh đã được gửi.') : tr('Chụp hàng tại nơi giao.'), style: const TextStyle(color: Colors.black54)),
          Wrap(spacing: 8, runSpacing: 8, children: [
            for (final (i, p) in _photos.indexed)
              Stack(children: [
                ClipRRect(borderRadius: BorderRadius.circular(8), child: Image.memory(p.$1, width: 100, height: 100, fit: BoxFit.cover)),
                Positioned(right: 0, top: 0, child: IconButton.filledTonal(tooltip: tr('Bỏ ảnh'), iconSize: 16, onPressed: () => setState(() => _photos.removeAt(i)), icon: const Icon(Icons.close))),
              ]),
          ]),
          const SizedBox(height: 16),
          Row(children: [
            Expanded(child: Text(tr('Chữ ký người nhận'), style: TextStyle(fontWeight: FontWeight.w700))),
            TextButton(onPressed: () { _sign.clear(); _signSent = false; }, child: Text(tr('Ký lại'))),
          ]),
          SignaturePad(controller: _sign),
          const SizedBox(height: 16),
          TextField(controller: _note, decoration: InputDecoration(labelText: tr('Ghi chú (không bắt buộc)'))),
          const SizedBox(height: 20),
          BusyButton(label: tr('Hoàn thành giao hàng'), icon: Icons.check, onPressed: _submit),
        ]),
      );
}

class SignatureController extends ChangeNotifier {
  final List<List<Offset>> strokes = [];
  final GlobalKey boundary = GlobalKey();
  bool get isEmpty => strokes.isEmpty;

  void begin(Offset p) { strokes.add([p]); notifyListeners(); }
  void move(Offset p) { if (strokes.isNotEmpty) strokes.last.add(p); notifyListeners(); }
  void clear() { strokes.clear(); notifyListeners(); }

  Future<Uint8List> toPng() async {
    final box = boundary.currentContext!.findRenderObject()! as RenderRepaintBoundary;
    final img = await box.toImage(pixelRatio: 2);
    final data = await img.toByteData(format: ui.ImageByteFormat.png);
    return data!.buffer.asUint8List();
  }
}

class SignaturePad extends StatelessWidget {
  const SignaturePad({super.key, required this.controller});
  final SignatureController controller;

  @override
  Widget build(BuildContext context) => RepaintBoundary(
        key: controller.boundary,
        child: Container(
          height: 190,
          clipBehavior: Clip.hardEdge,
          decoration: BoxDecoration(color: Colors.white, border: Border.all(color: Colors.black26), borderRadius: BorderRadius.circular(8)),
          // nhận cả kéo ngang và dọc để trang không cuộn khi đang ký
          child: GestureDetector(
            behavior: HitTestBehavior.opaque,
            onVerticalDragStart: (d) => controller.begin(d.localPosition),
            onVerticalDragUpdate: (d) => controller.move(d.localPosition),
            onHorizontalDragStart: (d) => controller.begin(d.localPosition),
            onHorizontalDragUpdate: (d) => controller.move(d.localPosition),
            child: CustomPaint(painter: _SignaturePainter(controller), size: Size.infinite),
          ),
        ),
      );
}

class _SignaturePainter extends CustomPainter {
  _SignaturePainter(this.c) : super(repaint: c);
  final SignatureController c;

  @override
  void paint(Canvas canvas, Size size) {
    final pen = Paint()
      ..color = const Color(0xFF0D3B66)
      ..strokeWidth = 2.6
      ..strokeCap = StrokeCap.round
      ..strokeJoin = StrokeJoin.round
      ..style = PaintingStyle.stroke;
    for (final s in c.strokes) {
      final path = Path()..moveTo(s.first.dx, s.first.dy);
      for (final p in s.skip(1)) {
        path.lineTo(p.dx, p.dy);
      }
      canvas.drawPath(path, pen);
    }
  }

  @override
  bool shouldRepaint(_SignaturePainter oldDelegate) => true;
}

class ExpenseScreen extends StatefulWidget {
  const ExpenseScreen({super.key, required this.tripId});
  final String tripId;

  @override
  State<ExpenseScreen> createState() => _ExpenseScreenState();
}

class _ExpenseScreenState extends State<ExpenseScreen> {
  final _amount = TextEditingController(), _note = TextEditingController();
  String? _type;
  (Uint8List, String)? _photo;

  Future<void> _save() async {
    final v = int.tryParse(_amount.text.replaceAll(RegExp(r'[.,\s]'), ''));
    if (v == null || v <= 0) {
      ScaffoldMessenger.of(context).showSnackBar(SnackBar(content: Text(tr('Nhập số tiền.'))));
      return;
    }
    final ok = await runAction(context, () async {
      final r = await api.post('/driver/trips/${widget.tripId}/expenses', {'typeId': _type, 'amount': v, 'note': _note.text.trim()}) as Map;
      final p = _photo;
      if (p != null) await api.uploadImage('/driver/expenses/${r['id']}/photos', p.$1, p.$2);
    }, success: tr('Đã gửi, chờ điều phối duyệt'));
    if (ok && mounted) Navigator.of(context).pop(true);
  }

  @override
  Widget build(BuildContext context) => Scaffold(
        appBar: AppBar(title: Text(tr('Chi phí dọc đường'))),
        body: AsyncView<List>(
          load: () async => await api.get('/catalog/ExpenseType') as List,
          builder: (context, types, _) => ListView(padding: const EdgeInsets.all(16), children: [
            Wrap(spacing: 8, children: [
              for (final t in types.cast<Map>()) ChoiceChip(label: Text('${t['name']}'), selected: _type == t['id'], onSelected: (_) => setState(() => _type = '${t['id']}')),
            ]),
            const SizedBox(height: 16),
            TextField(controller: _amount, keyboardType: TextInputType.number, decoration: InputDecoration(labelText: tr('Số tiền (đ)'))),
            const SizedBox(height: 12),
            TextField(controller: _note, decoration: InputDecoration(labelText: tr('Ghi chú'))),
            const SizedBox(height: 12),
            if (_photo != null) Padding(padding: const EdgeInsets.only(bottom: 8), child: Image.memory(_photo!.$1, height: 160)),
            OutlinedButton.icon(
              onPressed: () async {
                final x = await pickPhoto(context);
                if (x != null && mounted) setState(() => _photo = x);
              },
              icon: const Icon(Icons.receipt_long),
              label: Text(_photo == null ? tr('Chụp hoá đơn, biên lai') : tr('Chụp lại')),
            ),
            const SizedBox(height: 20),
            BusyButton(label: tr('Gửi duyệt'), onPressed: _save),
          ]),
        ),
      );
}

class FuelScreen extends StatefulWidget {
  const FuelScreen({super.key, required this.tripId});
  final String tripId;

  @override
  State<FuelScreen> createState() => _FuelScreenState();
}

class _FuelScreenState extends State<FuelScreen> {
  final _liters = TextEditingController(), _amount = TextEditingController(), _km = TextEditingController(), _station = TextEditingController();

  Future<void> _save() async {
    final ok = await runAction(
      context,
      () => api.post('/driver/trips/${widget.tripId}/fuel', {
        'liters': double.tryParse(_liters.text.replaceAll(',', '.')) ?? 0,
        'amount': int.tryParse(_amount.text.replaceAll(RegExp(r'[.,\s]'), '')) ?? 0,
        'odometerKm': int.tryParse(_km.text.replaceAll(RegExp(r'[.,\s]'), '')) ?? 0,
        'station': _station.text.trim(),
      }),
      success: tr('Đã ghi đổ dầu'),
    );
    if (ok && mounted) Navigator.of(context).pop(true);
  }

  @override
  Widget build(BuildContext context) => Scaffold(
        appBar: AppBar(title: Text(tr('Ghi đổ dầu'))),
        body: ListView(padding: const EdgeInsets.all(16), children: [
          TextField(controller: _liters, keyboardType: const TextInputType.numberWithOptions(decimal: true), decoration: InputDecoration(labelText: tr('Số lít'))),
          const SizedBox(height: 12),
          TextField(controller: _amount, keyboardType: TextInputType.number, decoration: InputDecoration(labelText: tr('Số tiền (đ)'))),
          const SizedBox(height: 12),
          TextField(controller: _km, keyboardType: TextInputType.number, decoration: InputDecoration(labelText: tr('Số km trên đồng hồ'))),
          const SizedBox(height: 12),
          TextField(controller: _station, decoration: InputDecoration(labelText: tr('Cửa hàng xăng dầu'))),
          const SizedBox(height: 20),
          BusyButton(label: tr('Lưu'), onPressed: _save),
        ]),
      );
}
