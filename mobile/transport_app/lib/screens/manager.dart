import 'package:flutter/material.dart';

import '../api.dart';
import '../labels.dart';
import '../widgets.dart';
import 'account.dart';
import 'customer.dart' show OrderCard;
import 'driver.dart' show TripCard;

/// Quản lý / điều phối: số liệu, giao xe, theo dõi chuyến, duyệt chi phí.
class ManagerHome extends StatefulWidget {
  const ManagerHome({super.key});

  @override
  State<ManagerHome> createState() => _ManagerHomeState();
}

class _ManagerHomeState extends State<ManagerHome> {
  int _tab = 0;

  @override
  Widget build(BuildContext context) => Scaffold(
        appBar: AppBar(title: Text(['Hôm nay', 'Giao xe', 'Chuyến xe', 'Duyệt chi phí', 'Tài khoản'][_tab]), actions: const [BellButton()]),
        body: switch (_tab) {
          0 => _Today(onTab: (i) => setState(() => _tab = i)),
          1 => const _Dispatch(),
          2 => const _Trips(),
          3 => const _Expenses(),
          _ => const AccountScreen(),
        },
        bottomNavigationBar: NavigationBar(
          selectedIndex: _tab,
          onDestinationSelected: (i) => setState(() => _tab = i),
          destinations: const [
            NavigationDestination(icon: Icon(Icons.dashboard_outlined), selectedIcon: Icon(Icons.dashboard), label: 'Hôm nay'),
            NavigationDestination(icon: Icon(Icons.alt_route), label: 'Giao xe'),
            NavigationDestination(icon: Icon(Icons.local_shipping_outlined), selectedIcon: Icon(Icons.local_shipping), label: 'Chuyến'),
            NavigationDestination(icon: Icon(Icons.receipt_outlined), selectedIcon: Icon(Icons.receipt), label: 'Chi phí'),
            NavigationDestination(icon: Icon(Icons.person_outline), selectedIcon: Icon(Icons.person), label: 'Tài khoản'),
          ],
        ),
      );
}

class _Today extends StatelessWidget {
  const _Today({required this.onTab});
  final ValueChanged<int> onTab;

  @override
  Widget build(BuildContext context) => AsyncView<Map>(
        load: () async => await api.get('/manager/snapshot') as Map,
        builder: (context, d, reload) {
          final red = Colors.red.shade700, orange = Colors.orange.shade800;
          Color? warn(dynamic v, Color c) => numOf(v) > 0 ? c : null;
          final orders = api.can('order.view');
          return ListView(padding: const EdgeInsets.all(12), children: [
            StatGrid(children: [
              Stat('${d['running']}', 'Chuyến đang chạy', onTap: () => onTab(2)),
              Stat('${d['waiting']}', 'Đơn chờ xếp xe', color: warn(d['waiting'], orange), onTap: () => onTab(1)),
              Stat('${d['late']}', 'Đơn trễ hẹn', color: warn(d['late'], red), onTap: orders ? () => go(context, const ManagerOrders(lateOnly: true)) : null),
              Stat('${d['requested']}', 'Đơn chờ xác nhận', color: warn(d['requested'], orange), onTap: orders ? () async { await go(context, const ManagerOrders(requested: true)); await reload(); } : null),
              Stat('${d['deliveredToday']}', 'Đơn giao hôm nay'),
              Stat('${d['pendingExpenses']}', 'Chi phí chờ duyệt', color: warn(d['pendingExpenses'], orange), onTap: () => onTab(3)),
            ]),
            if (d['monthRevenue'] != null) ...[
              const SizedBox(height: 18),
              const Text('Tháng này', style: TextStyle(fontWeight: FontWeight.w700, fontSize: 16)),
              const SizedBox(height: 8),
              StatGrid(children: [
                Stat(money(d['monthRevenue']), 'Doanh thu đơn đã giao'),
                Stat(money(d['monthMargin']), 'Lãi gộp', color: numOf(d['monthMargin']) < 0 ? red : Colors.green.shade700),
                Stat(d['onTimeRate'] == null ? '—' : '${qty(d['onTimeRate'])}%', 'Giao đúng hẹn'),
              ]),
            ],
            if (d['receivable'] != null) ...[
              const SizedBox(height: 18),
              const Text('Công nợ phải thu', style: TextStyle(fontWeight: FontWeight.w700, fontSize: 16)),
              const SizedBox(height: 8),
              StatGrid(children: [Stat(money(d['receivable']), 'Chưa thu'), Stat(money(d['overdue']), 'Quá hạn', color: warn(d['overdue'], red))]),
            ],
            if (orders) Padding(padding: const EdgeInsets.only(top: 18), child: OutlinedButton.icon(onPressed: () => go(context, const ManagerOrders()), icon: const Icon(Icons.search), label: const Text('Tìm đơn hàng'))),
          ]);
        },
      );
}

class ManagerOrders extends StatefulWidget {
  const ManagerOrders({super.key, this.lateOnly = false, this.requested = false});
  final bool lateOnly, requested;

  @override
  State<ManagerOrders> createState() => _ManagerOrdersState();
}

class _ManagerOrdersState extends State<ManagerOrders> {
  String _search = '';

  @override
  Widget build(BuildContext context) => Scaffold(
        appBar: AppBar(title: Text(widget.lateOnly ? 'Đơn trễ hẹn' : widget.requested ? 'Đơn chờ xác nhận' : 'Đơn hàng')),
        body: Column(children: [
          Padding(padding: const EdgeInsets.all(12), child: TextField(textInputAction: TextInputAction.search, onSubmitted: (s) => setState(() => _search = s.trim()), decoration: const InputDecoration(hintText: 'Số đơn, khách hàng, tên hàng', prefixIcon: Icon(Icons.search), isDense: true))),
          Expanded(
            child: AsyncView<Map>(
              key: ValueKey(_search),
              load: () async => await api.get('/manager/orders', {if (_search.isNotEmpty) 'search': _search, if (widget.lateOnly) 'late': 'true', if (widget.requested) 'requested': 'true'}) as Map,
              builder: (context, d, reload) {
                final items = (d['items'] as List).cast<Map>();
                if (items.isEmpty) return const EmptyState('Không có đơn nào.');
                return ListView(padding: const EdgeInsets.symmetric(horizontal: 12), children: [
                  for (final o in items)
                    OrderCard(
                      o,
                      showCustomer: true,
                      onTap: null,
                      trailing: o['status'] == 'Requested' && api.can('order.manage')
                          ? Padding(
                              padding: const EdgeInsets.only(top: 10),
                              child: BusyButton(label: 'Xác nhận đơn', onPressed: () async { if (await runAction(context, () => api.post('/manager/orders/${o['id']}/confirm'), success: 'Đã xác nhận ${o['code']}')) await reload(); }),
                            )
                          : null,
                    ),
                ]);
              },
            ),
          ),
        ]),
      );
}

const _legs = {'Full': 'Lấy → giao tận nơi', 'FirstMile': 'Lấy → cảng / sân bay', 'LastMile': 'Cảng / sân bay → giao'};

class _Dispatch extends StatefulWidget {
  const _Dispatch();

  @override
  State<_Dispatch> createState() => _DispatchState();
}

class _DispatchState extends State<_Dispatch> {
  final Map<String, Map> _sel = {};

  @override
  Widget build(BuildContext context) => AsyncView<List>(
        load: () async {
          final l = await api.get('/manager/candidates') as List;
          _sel.removeWhere((id, _) => !l.any((c) => (c as Map)['orderId'] == id));
          return l;
        },
        builder: (context, list, reload) {
          if (list.isEmpty) return const EmptyState('Tất cả đơn đã được xếp chuyến.', icon: Icons.task_alt);
          final kg = _sel.values.fold<num>(0, (s, c) => s + numOf(c['grossKg']));
          return Column(children: [
            Expanded(
              child: ListView(padding: const EdgeInsets.all(12), children: [
                for (final c in list.cast<Map>())
                  Card(
                    margin: const EdgeInsets.only(bottom: 8),
                    child: CheckboxListTile(
                      value: _sel.containsKey('${c['orderId']}'),
                      onChanged: (v) => setState(() => v == true ? _sel['${c['orderId']}'] = c : _sel.remove('${c['orderId']}')),
                      title: Text('${c['code']} · ${c['customerName']}', style: const TextStyle(fontWeight: FontWeight.w600)),
                      subtitle: Text('${c['suggestedLeg'] == 'LastMile' ? c['destPort'] : c['pickup']} → ${c['suggestedLeg'] == 'FirstMile' ? c['port'] : c['delivery']}\n${_legs[c['suggestedLeg']]} · ${qty(c['grossKg'])} kg · ${qty(c['cbm'])} m³\nLấy ${hm(c['pickupAt'])} · giao ${hm(c['deliveryDue'])}'),
                      isThreeLine: true,
                      secondary: Icon(modeIcon(c['mode'])),
                    ),
                  ),
              ]),
            ),
            if (_sel.isNotEmpty && api.can('dispatch.manage'))
              Padding(
                padding: const EdgeInsets.all(12),
                child: BusyButton(
                  label: 'Giao xe cho ${_sel.length} đơn · ${qty(kg)} kg',
                  icon: Icons.local_shipping,
                  onPressed: () async {
                    if (await go<bool>(context, AssignScreen(orders: _sel.values.toList())) == true) {
                      _sel.clear();
                      await reload();
                    }
                  },
                ),
              ),
          ]);
        },
      );
}

/// Chọn giờ chạy, xe và tài xế cho các đơn đã chọn.
class AssignScreen extends StatefulWidget {
  const AssignScreen({super.key, required this.orders});
  final List<Map> orders;

  @override
  State<AssignScreen> createState() => _AssignScreenState();
}

class _AssignScreenState extends State<AssignScreen> {
  late DateTime _start, _end;
  final _note = TextEditingController();
  String? _vehicle, _driver;

  @override
  void initState() {
    super.initState();
    final now = DateTime.now();
    final p = vn(widget.orders.first['pickupAt']);
    _start = p != null && p.isAfter(now) ? DateTime(p.year, p.month, p.day, p.hour, p.minute) : DateTime(now.year, now.month, now.day, now.hour + 1);
    final due = vn(widget.orders.first['deliveryDue']);
    final local = due == null ? null : DateTime(due.year, due.month, due.day, due.hour, due.minute);
    _end = widget.orders.first['suggestedLeg'] == 'Full' && local != null && local.isAfter(_start) ? local : _start.add(const Duration(hours: 8));
  }

  num get _kg => widget.orders.fold<num>(0, (s, c) => s + numOf(c['grossKg']));

  Future<void> _save() async {
    final ok = await runAction(
      context,
      () => api.post('/manager/trips', {
        'orders': [for (final o in widget.orders) {'orderId': o['orderId'], 'leg': o['suggestedLeg']}],
        'vehicleId': _vehicle, 'driverId': _driver, 'plannedStart': toUtcIso(_start), 'plannedEnd': toUtcIso(_end), 'note': _note.text.trim(),
      }),
      success: 'Đã lập chuyến, tài xế được báo trên app',
    );
    if (ok && mounted) Navigator.of(context).pop(true);
  }

  @override
  Widget build(BuildContext context) => Scaffold(
        appBar: AppBar(title: const Text('Giao xe')),
        body: Column(children: [
          Padding(
            padding: const EdgeInsets.fromLTRB(12, 12, 12, 0),
            child: Row(children: [
              Expanded(child: DateTimeField(label: 'Khởi hành', value: _start, onChanged: (d) => setState(() { final len = _end.difference(_start); _start = d; if (!_end.isAfter(d)) _end = d.add(len); _vehicle = _driver = null; }))),
              const SizedBox(width: 10),
              Expanded(child: DateTimeField(label: 'Kết thúc', value: _end, onChanged: (d) => setState(() { _end = d; _vehicle = _driver = null; }))),
            ]),
          ),
          Expanded(
            child: AsyncView<Map>(
              key: ValueKey('$_start$_end'),
              load: () async => await api.get('/manager/resources', {'from': toUtcIso(_start), 'to': toUtcIso(_end)}) as Map,
              builder: (context, r, _) => ListView(padding: const EdgeInsets.all(12), children: [
                Section('Xe · cần chở ${qty(_kg)} kg', children: [
                  for (final v in (r['vehicles'] as List).cast<Map>())
                    _Pick(
                      selected: _vehicle == v['id'],
                      enabled: v['busy'] != true && numOf(v['payloadKg']) >= _kg,
                      title: '${v['plate']} · ${v['type']}',
                      note: v['busy'] == true ? 'Đang bận' : numOf(v['payloadKg']) < _kg ? 'Quá tải, chở tối đa ${qty(v['payloadKg'])} kg' : 'Tải ${qty(v['payloadKg'])} kg · ${qty(v['volumeCbm'])} m³',
                      onTap: () => setState(() {
                        _vehicle = '${v['id']}';
                        for (final d in (r['drivers'] as List).cast<Map>()) {
                          if (_driver == null && d['defaultVehicleId'] == v['id'] && d['busy'] != true) _driver = '${d['id']}';
                        }
                      }),
                    ),
                ]),
                Section('Tài xế', children: [
                  for (final d in (r['drivers'] as List).cast<Map>()) _Pick(selected: _driver == d['id'], enabled: d['busy'] != true, title: '${d['fullName']}', note: d['busy'] == true ? 'Đang bận' : '${d['phone']}', onTap: () => setState(() => _driver = '${d['id']}')),
                ]),
                TextField(controller: _note, decoration: const InputDecoration(labelText: 'Ghi chú cho tài xế')),
                const SizedBox(height: 16),
                BusyButton(label: 'Lập chuyến', onPressed: _vehicle == null || _driver == null ? null : _save),
              ]),
            ),
          ),
        ]),
      );
}

class _Pick extends StatelessWidget {
  const _Pick({required this.selected, required this.enabled, required this.title, required this.note, required this.onTap});
  final bool selected, enabled;
  final String title, note;
  final VoidCallback onTap;

  @override
  Widget build(BuildContext context) => ListTile(
        contentPadding: EdgeInsets.zero,
        dense: true,
        enabled: enabled,
        leading: Icon(selected ? Icons.check_circle : Icons.circle_outlined, color: selected ? Theme.of(context).colorScheme.primary : null),
        title: Text(title, style: TextStyle(fontWeight: selected ? FontWeight.w700 : FontWeight.w400, fontSize: 15)),
        subtitle: Text(note),
        onTap: onTap,
      );
}

class _Trips extends StatelessWidget {
  const _Trips();

  @override
  Widget build(BuildContext context) => AsyncView<Map>(
        load: () async => await api.get('/manager/trips', {'open': 'true'}) as Map,
        builder: (context, d, reload) {
          final items = (d['items'] as List).cast<Map>();
          if (items.isEmpty) return const EmptyState('Không có chuyến nào đang mở.', icon: Icons.local_shipping_outlined);
          return ListView(padding: const EdgeInsets.all(12), children: [for (final t in items) TripCard(t, onTap: () async { await go(context, ManagerTripScreen(id: '${t['id']}')); await reload(); })]);
        },
      );
}

class ManagerTripScreen extends StatelessWidget {
  const ManagerTripScreen({super.key, required this.id});
  final String id;

  @override
  Widget build(BuildContext context) => Scaffold(
        appBar: AppBar(title: const Text('Theo dõi chuyến')),
        body: AsyncView<Map>(
          load: () async => await api.get('/manager/trips/$id') as Map,
          builder: (context, t, reload) {
            final (label, color) = tripStatus(t['status']);
            return ListView(padding: const EdgeInsets.all(12), children: [
              Section('${t['code']}', action: Tag(label, color), children: [
                InfoRow('Xe', '${t['plate'] ?? 'Chưa giao'} ${t['vehicleType'] ?? ''}'),
                InfoRow('Tài xế', '${t['driverName'] ?? ''} ${t['driverPhone'] ?? ''}'),
                InfoRow('Nhà xe', t['carrierName'] as String?),
                InfoRow('Thời gian', '${hm(t['plannedStart'])} → ${hm(t['plannedEnd'])}'),
                InfoRow('Vị trí lúc', t['lastPositionAt'] == null ? null : hm(t['lastPositionAt'])),
                for (final w in (t['warnings'] as List)) Text('$w', style: TextStyle(color: Colors.orange.shade800)),
                Wrap(spacing: 8, children: [
                  if (t['lastLat'] != null) OutlinedButton.icon(onPressed: () => openUri(context, mapPoint(t['lastLat'], t['lastLng'])), icon: const Icon(Icons.map_outlined), label: const Text('Xem vị trí')),
                  if (t['driverPhone'] != null) OutlinedButton.icon(onPressed: () => openUri(context, Uri(scheme: 'tel', path: '${t['driverPhone']}')), icon: const Icon(Icons.call), label: const Text('Gọi tài xế')),
                ]),
              ]),
              for (final s in (t['stops'] as List).cast<Map>())
                Card(
                  margin: const EdgeInsets.only(bottom: 8),
                  child: ListTile(
                    leading: CircleAvatar(radius: 14, child: Text('${s['seq']}', style: const TextStyle(fontSize: 12))),
                    title: Text('${s['kind'] == 'Pickup' ? 'Lấy' : 'Giao'} · ${s['orderCode']}'),
                    subtitle: Text([s['place'], if (s['doneAt'] != null) hm(s['doneAt']), if (s['receiverName'] != null) 'Người nhận ${s['receiverName']}', s['failReason']].where((x) => x != null).join('\n')),
                    trailing: Tag(stopStatus(s['status']).$1, stopStatus(s['status']).$2),
                  ),
                ),
            ]);
          },
        ),
      );
}

class _Expenses extends StatelessWidget {
  const _Expenses();

  Future<void> _decide(BuildContext context, Map e, bool ok, Future<void> Function() reload) async {
    String? reason;
    if (!ok) {
      reason = await promptDialog(context, 'Từ chối chi phí', 'Lý do gửi tài xế');
      if (reason == null || reason.isEmpty || !context.mounted) return;
    }
    if (await runAction(context, () => api.post('/manager/expenses/${e['id']}/decide', {'approve': ok, 'reason': reason}), success: ok ? 'Đã duyệt' : 'Đã từ chối')) await reload();
  }

  @override
  Widget build(BuildContext context) => AsyncView<Map>(
        load: () async => await api.get('/manager/expenses') as Map,
        builder: (context, d, reload) {
          final items = (d['items'] as List).cast<Map>();
          if (items.isEmpty) return const EmptyState('Không có chi phí nào chờ duyệt.', icon: Icons.task_alt);
          return ListView(padding: const EdgeInsets.all(12), children: [
            for (final e in items)
              Section('${money(e['amount'])} · ${e['typeName'] ?? 'Khác'}', children: [
                InfoRow('Chuyến', '${e['tripCode']}'),
                InfoRow('Tài xế', e['driverName'] as String?),
                InfoRow('Ghi chú', e['note'] as String?),
                InfoRow('Lúc', hm(e['at'])),
                if (api.can('dispatch.manage'))
                  Row(mainAxisAlignment: MainAxisAlignment.end, children: [
                    TextButton(onPressed: () => _decide(context, e, false, reload), child: const Text('Từ chối')),
                    const SizedBox(width: 8),
                    FilledButton(onPressed: () => _decide(context, e, true, reload), child: const Text('Duyệt')),
                  ]),
              ]),
          ]);
        },
      );
}
