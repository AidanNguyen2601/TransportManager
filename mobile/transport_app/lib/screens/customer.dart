import 'package:flutter/material.dart';
import 'package:flutter/services.dart';

import '../api.dart';
import '../labels.dart';
import '../widgets.dart';
import 'account.dart';

/// Khách hàng: đơn hàng, báo giá, công nợ.
class CustomerHome extends StatefulWidget {
  const CustomerHome({super.key});

  @override
  State<CustomerHome> createState() => _CustomerHomeState();
}

class _CustomerHomeState extends State<CustomerHome> {
  int _tab = 0;

  @override
  Widget build(BuildContext context) => Scaffold(
        appBar: AppBar(title: Text(['Trang chủ', 'Đơn hàng', 'Báo giá', 'Công nợ', 'Tài khoản'][_tab]), actions: const [BellButton()]),
        body: switch (_tab) {
          0 => _Overview(onTab: (i) => setState(() => _tab = i)),
          1 => const _Orders(),
          2 => const _Quotes(),
          3 => const _Statements(),
          _ => const AccountScreen(),
        },
        floatingActionButton: _tab > 1
            ? null
            : FloatingActionButton.extended(
                icon: const Icon(Icons.add),
                label: const Text('Gửi hàng'),
                onPressed: () async {
                  final id = await go<String>(context, const NewOrderScreen());
                  if (id != null && context.mounted) {
                    setState(() => _tab = 1);
                    await go(context, CustomerOrderScreen(id: id));
                  }
                },
              ),
        bottomNavigationBar: NavigationBar(
          selectedIndex: _tab,
          onDestinationSelected: (i) => setState(() => _tab = i),
          destinations: const [
            NavigationDestination(icon: Icon(Icons.home_outlined), selectedIcon: Icon(Icons.home), label: 'Trang chủ'),
            NavigationDestination(icon: Icon(Icons.inventory_2_outlined), selectedIcon: Icon(Icons.inventory_2), label: 'Đơn hàng'),
            NavigationDestination(icon: Icon(Icons.request_quote_outlined), selectedIcon: Icon(Icons.request_quote), label: 'Báo giá'),
            NavigationDestination(icon: Icon(Icons.receipt_long_outlined), selectedIcon: Icon(Icons.receipt_long), label: 'Công nợ'),
            NavigationDestination(icon: Icon(Icons.person_outline), selectedIcon: Icon(Icons.person), label: 'Tài khoản'),
          ],
        ),
      );
}

class _Overview extends StatelessWidget {
  const _Overview({required this.onTab});
  final ValueChanged<int> onTab;

  @override
  Widget build(BuildContext context) => AsyncView<Map>(
        load: () async => await api.get('/customer/home') as Map,
        builder: (context, d, reload) {
          final orders = (d['orders'] as List).cast<Map>();
          final overdue = numOf(d['overdue']);
          return ListView(padding: const EdgeInsets.fromLTRB(12, 12, 12, 90), children: [
            StatGrid(children: [
              Stat('${d['openOrders']}', 'Đơn đang xử lý', onTap: () => onTab(1)),
              Stat('${d['waitingQuotes']}', 'Báo giá chờ trả lời', color: numOf(d['waitingQuotes']) > 0 ? Colors.orange.shade800 : null, onTap: () => onTab(2)),
              Stat(money(d['outstanding']), overdue > 0 ? 'Cần thanh toán, quá hạn ${money(overdue)}' : 'Cần thanh toán', color: overdue > 0 ? Colors.red.shade700 : null, onTap: () => onTab(3)),
            ]),
            const SizedBox(height: 16),
            const Text('Đơn đang vận chuyển', style: TextStyle(fontWeight: FontWeight.w700, fontSize: 16)),
            const SizedBox(height: 8),
            if (orders.isEmpty) const Text('Chưa có đơn nào.', style: TextStyle(color: Colors.black54)),
            for (final o in orders) OrderCard(o, onTap: () async { await go(context, CustomerOrderScreen(id: '${o['id']}')); await reload(); }),
          ]);
        },
      );
}

class OrderCard extends StatelessWidget {
  const OrderCard(this.o, {super.key, required this.onTap, this.showCustomer = false, this.trailing});
  final Map o;
  final VoidCallback? onTap;
  final bool showCustomer;
  final Widget? trailing;

  @override
  Widget build(BuildContext context) {
    final (label, color) = orderStatus(o['status']);
    final isLate = o['late'] == true;
    return Card(
      margin: const EdgeInsets.only(bottom: 10),
      child: InkWell(
        borderRadius: BorderRadius.circular(12),
        onTap: onTap,
        child: Padding(
          padding: const EdgeInsets.all(14),
          child: Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
            Row(children: [
              Icon(modeIcon(o['mode']), size: 20, color: Theme.of(context).colorScheme.primary),
              const SizedBox(width: 8),
              Expanded(child: Text('${o['code']}', style: const TextStyle(fontWeight: FontWeight.w700, fontSize: 16))),
              Tag(label, color),
            ]),
            const SizedBox(height: 6),
            if (showCustomer) Text('${o['customerName']}', style: const TextStyle(fontWeight: FontWeight.w600)),
            Text('${o['from']} → ${o['to']}'),
            Text('${o['packages']} kiện · ${qty(o['grossKg'])} kg · ${qty(o['cbm'])} m³', style: const TextStyle(color: Colors.black54, fontSize: 13)),
            Text(
              o['deliveredAt'] != null ? 'Đã giao ${hm(o['deliveredAt'])}' : o['deliveryDue'] == null ? 'Chưa hẹn giờ giao' : '${isLate ? 'Trễ hẹn' : 'Hẹn giao'} ${hm(o['deliveryDue'])}',
              style: TextStyle(color: isLate ? Colors.red.shade700 : Colors.black54, fontSize: 13),
            ),
            ?trailing,
          ]),
        ),
      ),
    );
  }
}

class _Orders extends StatefulWidget {
  const _Orders();

  @override
  State<_Orders> createState() => _OrdersState();
}

class _OrdersState extends State<_Orders> {
  bool _open = true;
  String _search = '';

  @override
  Widget build(BuildContext context) => Column(children: [
        Padding(
          padding: const EdgeInsets.fromLTRB(12, 12, 12, 0),
          child: TextField(textInputAction: TextInputAction.search, onSubmitted: (s) => setState(() => _search = s.trim()), decoration: const InputDecoration(hintText: 'Tìm số đơn, PO, tên hàng', prefixIcon: Icon(Icons.search), isDense: true)),
        ),
        Padding(
          padding: const EdgeInsets.all(8),
          child: SegmentedButton<bool>(
            segments: const [ButtonSegment(value: true, label: Text('Đang xử lý')), ButtonSegment(value: false, label: Text('Tất cả'))],
            selected: {_open},
            onSelectionChanged: (s) => setState(() => _open = s.first),
          ),
        ),
        Expanded(
          child: AsyncView<Map>(
            key: ValueKey('$_open|$_search'),
            load: () async => await api.get('/customer/orders', {'open': '$_open', if (_search.isNotEmpty) 'search': _search}) as Map,
            builder: (context, d, reload) {
              final items = (d['items'] as List).cast<Map>();
              if (items.isEmpty) return const EmptyState('Không có đơn nào.', icon: Icons.inventory_2_outlined);
              return ListView(padding: const EdgeInsets.fromLTRB(12, 0, 12, 90), children: [
                for (final o in items) OrderCard(o, onTap: () async { await go(context, CustomerOrderScreen(id: '${o['id']}')); await reload(); }),
              ]);
            },
          ),
        ),
      ]);
}

class CustomerOrderScreen extends StatelessWidget {
  const CustomerOrderScreen({super.key, required this.id});
  final String id;

  Future<void> _cancel(BuildContext context, Future<void> Function() reload) async {
    final r = await promptDialog(context, 'Huỷ yêu cầu', 'Lý do', yes: 'Huỷ yêu cầu');
    if (r == null || !context.mounted) return;
    if (await runAction(context, () => api.post('/customer/orders/$id/cancel', {'reason': r}), success: 'Đã huỷ yêu cầu')) await reload();
  }

  @override
  Widget build(BuildContext context) => Scaffold(
        appBar: AppBar(title: const Text('Chi tiết đơn hàng')),
        body: AsyncView<Map>(
          load: () async => await api.get('/customer/orders/$id') as Map,
          builder: (context, o, reload) {
            final (label, color) = orderStatus(o['status']);
            final ship = o['shipment'] as Map?;
            final stops = (o['stops'] as List).cast<Map>();
            final live = stops.where((s) => s['tripLat'] != null).toList();
            final docs = ((ship?['documents'] as List?) ?? const []).cast<Map>();
            final files = (o['files'] as List).cast<Map>();
            final pod = (o['pod'] as List).cast<Map>();
            return ListView(padding: const EdgeInsets.all(12), children: [
              Section('${o['code']}', action: Tag(label, color), children: [
                InfoRow('Phương thức', '${o['modeName']}'),
                InfoRow('Từ', '${o['from']}\n${o['pickupAddress']}'),
                InfoRow('Đến', '${o['to']}\n${o['deliveryAddress']}'),
                InfoRow('Người nhận', '${o['consigneeName'] ?? ''} ${o['consigneePhone'] ?? ''}'),
                InfoRow('Hàng', '${o['cargoDescription']} · ${o['packages']} kiện · ${qty(o['grossKg'])} kg · ${qty(o['cbm'])} m³'),
                InfoRow('Tính cước', '${qty(o['chargeableQty'])} ${o['unit']}'),
                InfoRow('Số PO', o['customerRef'] as String?),
                InfoRow('Hẹn giao', o['deliveryDue'] == null ? null : '${hm(o['deliveryDue'])}${o['late'] == true ? ' (trễ hẹn)' : ''}'),
                InfoRow('Lý do huỷ', o['cancelReason'] as String?),
                Row(children: [
                  Expanded(child: InfoRow('Mã tra cứu', '${o['trackingCode']}', strong: true)),
                  IconButton(
                    tooltip: 'Sao chép mã',
                    icon: const Icon(Icons.copy, size: 18),
                    onPressed: () async {
                      final m = ScaffoldMessenger.of(context);
                      await Clipboard.setData(ClipboardData(text: '${o['trackingCode']}'));
                      m.showSnackBar(const SnackBar(content: Text('Đã sao chép. Gửi mã này cho người nhận để tra cứu.')));
                    },
                  ),
                ]),
                if (o['status'] == 'Requested') OutlinedButton(onPressed: () => _cancel(context, reload), child: const Text('Huỷ yêu cầu')),
              ]),
              if (live.isNotEmpty)
                Section('Xe đang chở hàng', children: [
                  InfoRow('Xe', '${live.first['plate']}'),
                  InfoRow('Tài xế', '${live.first['driverName'] ?? ''}'),
                  InfoRow('Cập nhật', hm(live.first['positionAt'])),
                  Wrap(spacing: 8, children: [
                    OutlinedButton.icon(onPressed: () => openUri(context, mapPoint(live.first['tripLat'], live.first['tripLng'])), icon: const Icon(Icons.map_outlined), label: const Text('Xem vị trí')),
                    if (live.first['driverPhone'] != null) OutlinedButton.icon(onPressed: () => openUri(context, Uri(scheme: 'tel', path: '${live.first['driverPhone']}')), icon: const Icon(Icons.call), label: const Text('Gọi tài xế')),
                  ]),
                ]),
              if (ship != null)
                Section('Vận chuyển quốc tế', children: [
                  InfoRow('Vận đơn', [ship['masterNo'], ship['houseNo']].where((x) => x != null).join(' / ')),
                  InfoRow('Tàu / chuyến bay', '${ship['vesselFlight'] ?? ''} ${ship['voyage'] ?? ''}'),
                  InfoRow('Khởi hành', '${hm(ship['atd'] ?? ship['etd'])}${ship['atd'] == null ? ' (dự kiến)' : ''}'),
                  InfoRow('Đến', '${hm(ship['ata'] ?? ship['eta'])}${ship['ata'] == null ? ' (dự kiến)' : ''}'),
                  InfoRow('Container', (ship['containers'] as List).join(', ')),
                ]),
              if (docs.isNotEmpty || files.isNotEmpty)
                Section('Chứng từ', children: [
                  for (final d in docs) ListTile(contentPadding: EdgeInsets.zero, dense: true, leading: const Icon(Icons.description_outlined), title: Text('${d['name']}'), subtitle: Text('${d['fileName']}'), onTap: () => openUri(context, api.fileUri('${d['attachmentId']}'))),
                  for (final f in files) ListTile(contentPadding: EdgeInsets.zero, dense: true, leading: const Icon(Icons.attach_file), title: Text('${f['fileName']}'), onTap: () => openUri(context, api.fileUri('${f['id']}'))),
                ]),
              if (pod.isNotEmpty) Section('Ảnh và chữ ký giao hàng', children: [Wrap(spacing: 8, runSpacing: 8, children: [for (final p in pod) Thumb('${p['id']}')])]),
              Section('Hành trình', children: [
                for (final (i, m) in (o['milestones'] as List).cast<Map>().indexed)
                  ListTile(
                    contentPadding: EdgeInsets.zero,
                    dense: true,
                    leading: Icon(m['code'] == 'Exception' ? Icons.warning_amber : i == 0 ? Icons.radio_button_checked : Icons.circle_outlined, size: 20, color: m['code'] == 'Exception' ? Colors.red : i == 0 ? Theme.of(context).colorScheme.primary : Colors.black38),
                    title: Text('${m['name']}', style: TextStyle(fontWeight: i == 0 ? FontWeight.w700 : FontWeight.w400)),
                    subtitle: Text([hm(m['at']), m['place'], m['note']].where((x) => x != null && '$x'.isNotEmpty).join(' · ')),
                  ),
              ]),
            ]);
          },
        ),
      );
}

/// Gửi yêu cầu vận chuyển.
class NewOrderScreen extends StatefulWidget {
  const NewOrderScreen({super.key});

  @override
  State<NewOrderScreen> createState() => _NewOrderScreenState();
}

class _NewOrderScreenState extends State<NewOrderScreen> {
  final _pickup = TextEditingController(), _pickName = TextEditingController(), _pickPhone = TextEditingController(), _drop = TextEditingController(), _dropName = TextEditingController(), _dropPhone = TextEditingController();
  final _cargo = TextEditingController(), _packs = TextEditingController(text: '1'), _kg = TextEditingController(), _cbm = TextEditingController(), _cont = TextEditingController(text: '1'), _po = TextEditingController(), _note = TextEditingController();
  String _mode = 'Ltl', _dir = 'Domestic';
  String? _from, _to;
  DateTime? _at, _due;
  bool get _intl => _mode != 'Ftl' && _mode != 'Ltl';

  num _n(TextEditingController c) => num.tryParse(c.text.trim().replaceAll(',', '.')) ?? 0;

  Future<void> _send() async {
    String? id;
    final ok = await runAction(context, () async {
      final r = await api.post('/customer/orders', {
        'mode': _mode, 'direction': _dir, 'originId': _from, 'pickupAddress': _pickup.text.trim(), 'pickupContact': _pickName.text.trim(), 'pickupPhone': _pickPhone.text.trim(), 'pickupAt': _at == null ? null : toUtcIso(_at!),
        'destinationId': _to, 'deliveryAddress': _drop.text.trim(), 'consigneeName': _dropName.text.trim(), 'consigneePhone': _dropPhone.text.trim(), 'deliveryDue': _due == null ? null : toUtcIso(_due!),
        'cargoDescription': _cargo.text.trim(), 'packages': _n(_packs).toInt(), 'grossKg': _n(_kg), 'cbm': _n(_cbm), 'containers': _mode == 'SeaFcl' ? _n(_cont).toInt() : 0, 'containerType': _mode == 'SeaFcl' ? '40HC' : null, 'customerRef': _po.text.trim(), 'note': _note.text.trim(),
      }) as Map;
      id = '${r['id']}';
    }, success: 'Đã gửi yêu cầu. Chúng tôi sẽ xác nhận sớm.');
    if (ok && mounted) Navigator.of(context).pop(id);
  }

  Widget _place(List<Map> all, String label, String? value, ValueChanged<String?> set) {
    final list = all.where((l) => switch (_mode) { 'SeaFcl' || 'SeaLcl' => l['kind'] == 'SeaPort', 'Air' || 'Express' => l['kind'] == 'Airport', 'CrossBorder' => true, _ => l['countryCode'] == 'VN' && (l['kind'] == 'Warehouse' || l['kind'] == 'Address') }).toList();
    return DropdownButtonFormField<String>(
      key: ValueKey('$label$_mode'),
      isExpanded: true,
      initialValue: list.any((l) => l['id'] == value) ? value : null,
      decoration: InputDecoration(labelText: label),
      items: [for (final l in list) DropdownMenuItem(value: '${l['id']}', child: Text('${l['name']}', overflow: TextOverflow.ellipsis))],
      onChanged: set,
    );
  }

  Widget _text(TextEditingController c, String label, {bool number = false, bool phone = false, int lines = 1}) => Padding(
        padding: const EdgeInsets.only(top: 12),
        child: TextField(controller: c, maxLines: lines, keyboardType: number ? const TextInputType.numberWithOptions(decimal: true) : phone ? TextInputType.phone : null, decoration: InputDecoration(labelText: label)),
      );

  Widget _pair(Widget a, Widget b) => Row(crossAxisAlignment: CrossAxisAlignment.start, children: [Expanded(child: a), const SizedBox(width: 10), Expanded(child: b)]);

  @override
  Widget build(BuildContext context) => Scaffold(
        appBar: AppBar(title: const Text('Yêu cầu vận chuyển')),
        body: AsyncView<List>(
          load: () async => await api.get('/locations') as List,
          builder: (context, data, _) {
            final locs = data.cast<Map>();
            return ListView(padding: const EdgeInsets.all(12), children: [
              Section('Dịch vụ', children: [
                Wrap(spacing: 8, runSpacing: 4, children: [
                  for (final m in modes.entries)
                    ChoiceChip(avatar: Icon(modeIcon(m.key), size: 18), label: Text(m.value), selected: _mode == m.key, onSelected: (_) => setState(() { _mode = m.key; _from = _to = null; _dir = _intl ? (_dir == 'Domestic' ? 'Export' : _dir) : 'Domestic'; })),
                ]),
                if (_intl)
                  Padding(
                    padding: const EdgeInsets.only(top: 10),
                    child: SegmentedButton<String>(segments: const [ButtonSegment(value: 'Export', label: Text('Xuất khẩu')), ButtonSegment(value: 'Import', label: Text('Nhập khẩu'))], selected: {_dir}, onSelectionChanged: (s) => setState(() => _dir = s.first)),
                  ),
              ]),
              Section('Lấy hàng', children: [
                const SizedBox(height: 4),
                _place(locs, _intl ? 'Cảng / sân bay / cửa khẩu đi' : 'Kho có sẵn (không bắt buộc)', _from, (v) => setState(() => _from = v)),
                _text(_pickup, 'Địa chỉ lấy hàng', lines: 2),
                _pair(_text(_pickName, 'Người giao'), _text(_pickPhone, 'Điện thoại', phone: true)),
                const SizedBox(height: 12),
                DateTimeField(label: 'Giờ lấy hàng', value: _at, onChanged: (d) => setState(() => _at = d)),
              ]),
              Section('Giao hàng', children: [
                const SizedBox(height: 4),
                _place(locs, _intl ? 'Cảng / sân bay / cửa khẩu đến' : 'Kho có sẵn (không bắt buộc)', _to, (v) => setState(() => _to = v)),
                _text(_drop, 'Địa chỉ giao hàng', lines: 2),
                _pair(_text(_dropName, 'Người nhận'), _text(_dropPhone, 'Điện thoại', phone: true)),
                const SizedBox(height: 12),
                DateTimeField(label: 'Cần giao trước', value: _due, onChanged: (d) => setState(() => _due = d)),
              ]),
              Section('Hàng hoá', children: [
                _text(_cargo, 'Tên hàng'),
                _pair(_text(_packs, 'Số kiện', number: true), _text(_kg, 'Tổng kg', number: true)),
                _pair(_text(_cbm, 'Tổng m³', number: true), _mode == 'SeaFcl' ? _text(_cont, 'Số container 40HC', number: true) : _text(_po, 'Số PO')),
                if (_mode == 'SeaFcl') _text(_po, 'Số PO'),
                _text(_note, 'Ghi chú', lines: 2),
              ]),
              BusyButton(label: 'Gửi yêu cầu', onPressed: _send),
            ]);
          },
        ),
      );
}

class _Quotes extends StatelessWidget {
  const _Quotes();

  @override
  Widget build(BuildContext context) => AsyncView<Map>(
        load: () async => await api.get('/customer/quotes') as Map,
        builder: (context, d, reload) {
          final items = (d['items'] as List).cast<Map>();
          if (items.isEmpty) return const EmptyState('Chưa có báo giá.', icon: Icons.request_quote_outlined);
          return ListView(padding: const EdgeInsets.all(12), children: [
            for (final q in items)
              Card(
                margin: const EdgeInsets.only(bottom: 10),
                child: ListTile(
                  leading: Icon(modeIcon(q['mode'])),
                  title: Text('${q['code']} · ${money(q['totalVnd'])}', style: const TextStyle(fontWeight: FontWeight.w700)),
                  subtitle: Text('${q['from']} → ${q['to']}\nHiệu lực đến ${dmy(q['validUntil'])}'),
                  isThreeLine: true,
                  trailing: Tag(quoteStatus(q['status']).$1, quoteStatus(q['status']).$2),
                  onTap: () async { await go(context, QuoteScreen(id: '${q['id']}')); await reload(); },
                ),
              ),
          ]);
        },
      );
}

class QuoteScreen extends StatelessWidget {
  const QuoteScreen({super.key, required this.id});
  final String id;

  @override
  Widget build(BuildContext context) => Scaffold(
        appBar: AppBar(title: const Text('Báo giá')),
        body: AsyncView<Map>(
          load: () async => await api.get('/customer/quotes/$id') as Map,
          builder: (context, q, reload) => ListView(padding: const EdgeInsets.all(12), children: [
            Section('${q['code']}', action: Tag(quoteStatus(q['status']).$1, quoteStatus(q['status']).$2), children: [
              InfoRow('Dịch vụ', '${q['modeName']}'),
              InfoRow('Tuyến', '${q['from']} → ${q['to']}'),
              InfoRow('Hàng', '${q['cargoDescription']} · ${qty(q['grossKg'])} kg · ${qty(q['cbm'])} m³'),
              InfoRow('Tính cước', '${qty(q['chargeableQty'])} ${q['unit']}'),
              InfoRow('Thời gian', q['transitDays'] == null ? null : '${q['transitDays']} ngày'),
              InfoRow('Hiệu lực đến', dmy(q['validUntil'])),
            ]),
            Section('Chi phí', children: [
              for (final l in (q['lines'] as List).cast<Map>())
                Padding(
                  padding: const EdgeInsets.symmetric(vertical: 6),
                  child: Row(crossAxisAlignment: CrossAxisAlignment.start, children: [
                    Expanded(child: Text('${l['description']}\n${qty(l['quantity'])} ${l['unit']} × ${qty(l['unitPrice'])} ${l['currency']}')),
                    Text(money(numOf(l['amountVnd']) + numOf(l['vatVnd'])), style: const TextStyle(fontWeight: FontWeight.w600)),
                  ]),
                ),
              const Divider(),
              Row(children: [const Expanded(child: Text('Tổng gồm VAT', style: TextStyle(fontWeight: FontWeight.w700))), Text(money(q['totalVnd']), style: const TextStyle(fontWeight: FontWeight.w700, fontSize: 18))]),
              if (q['terms'] != null) Padding(padding: const EdgeInsets.only(top: 10), child: Text('${q['terms']}', style: const TextStyle(color: Colors.black54, fontSize: 13))),
            ]),
            if (q['status'] == 'Sent') ...[
              BusyButton(
                label: 'Đồng ý, đặt vận chuyển',
                icon: Icons.check,
                onPressed: () async {
                  if (!await confirmDialog(context, 'Đồng ý báo giá ${money(q['totalVnd'])} và tạo đơn hàng?')) return;
                  if (!context.mounted) return;
                  String? order;
                  if (await runAction(context, () async => order = '${(await api.post('/customer/quotes/$id/accept') as Map)['orderId']}', success: 'Đã tạo đơn hàng') && context.mounted) {
                    await reload();
                    if (context.mounted) await go(context, CustomerOrderScreen(id: order!));
                  }
                },
              ),
              const SizedBox(height: 8),
              OutlinedButton(
                onPressed: () async {
                  final r = await promptDialog(context, 'Từ chối báo giá', 'Lý do (không bắt buộc)');
                  if (r != null && context.mounted && await runAction(context, () => api.post('/customer/quotes/$id/reject', {'reason': r}))) await reload();
                },
                child: const Text('Từ chối'),
              ),
            ],
            if (q['orderId'] != null) BusyButton(label: 'Mở đơn hàng', onPressed: () async => go(context, CustomerOrderScreen(id: '${q['orderId']}'))),
          ]),
        ),
      );
}

class _Statements extends StatelessWidget {
  const _Statements();

  @override
  Widget build(BuildContext context) => AsyncView<Map>(
        load: () async => await api.get('/customer/statements') as Map,
        builder: (context, d, reload) {
          final items = (d['items'] as List).cast<Map>();
          if (items.isEmpty) return const EmptyState('Chưa có bảng kê.', icon: Icons.receipt_long_outlined);
          return ListView(padding: const EdgeInsets.all(12), children: [
            for (final s in items)
              Card(
                margin: const EdgeInsets.only(bottom: 10),
                child: ListTile(
                  title: Text('${s['code']} · ${money(s['total'])}', style: const TextStyle(fontWeight: FontWeight.w700)),
                  subtitle: Text(numOf(s['remaining']) > 0 ? 'Còn ${money(s['remaining'])}, hạn ${dmy(s['dueDate'])}${s['hasPending'] == true ? '\nĐang chờ đối soát' : ''}' : 'Ngày ${dmy(s['date'])}'),
                  trailing: Tag(statementStatus(s['status'], s['overdue'] == true).$1, statementStatus(s['status'], s['overdue'] == true).$2),
                  onTap: () async { await go(context, StatementScreen(id: '${s['id']}')); await reload(); },
                ),
              ),
          ]);
        },
      );
}

class StatementScreen extends StatelessWidget {
  const StatementScreen({super.key, required this.id});
  final String id;

  Future<void> _report(BuildContext context, Map s, Future<void> Function() reload) async {
    final ref = await promptDialog(context, 'Đã chuyển ${money(s['remaining'])}', 'Mã giao dịch ngân hàng (không bắt buộc)', yes: 'Báo đã chuyển');
    if (ref == null || !context.mounted) return;
    if (await runAction(context, () => api.post('/customer/statements/$id/report-payment', {'amount': s['remaining'], 'reference': ref}), success: 'Đã gửi. Kế toán sẽ đối soát và xác nhận.')) await reload();
  }

  @override
  Widget build(BuildContext context) => Scaffold(
        appBar: AppBar(title: const Text('Bảng kê')),
        body: AsyncView<Map>(
          load: () async => await api.get('/customer/statements/$id') as Map,
          builder: (context, s, reload) {
            final qr = s['qr'] as Map?;
            final pays = (s['payments'] as List).cast<Map>();
            final pending = pays.any((p) => p['status'] == 'Pending');
            final st = statementStatus(s['status'], s['overdue'] == true);
            return ListView(padding: const EdgeInsets.all(12), children: [
              Section('${s['code']}', action: Tag(st.$1, st.$2), children: [
                InfoRow('Ngày', dmy(s['date'])),
                InfoRow('Hạn thanh toán', dmy(s['dueDate'])),
                InfoRow('Số hoá đơn', s['externalInvoiceNo'] as String?),
                InfoRow('Tổng gồm VAT', money(s['total'])),
                InfoRow('Đã trả', money(s['paid'])),
                InfoRow('Còn lại', money(s['remaining']), strong: true),
              ]),
              if (qr != null)
                Section('Thanh toán bằng mã VietQR', children: [
                  Center(child: AuthImage(api.apiUrl('/customer/statements/$id/qr.png'), size: 230, fit: BoxFit.contain)),
                  InfoRow('Ngân hàng', '${qr['bankName']} · ${qr['accountNo']}'),
                  InfoRow('Chủ tài khoản', '${qr['accountName']}'),
                  InfoRow('Nội dung', '${qr['content']}', strong: true),
                  const SizedBox(height: 8),
                  pending ? const Text('Khoản chuyển của bạn đang chờ kế toán xác nhận.', style: TextStyle(color: Colors.black54)) : BusyButton(label: 'Tôi đã chuyển khoản', onPressed: () => _report(context, s, reload)),
                ]),
              if (pays.isNotEmpty)
                Section('Các lần thanh toán', children: [
                  for (final p in pays) ListTile(contentPadding: EdgeInsets.zero, dense: true, title: Text(money(p['amount'])), subtitle: Text([dmy(p['paidOn']), p['reference'], p['rejectReason']].where((x) => x != null && '$x'.isNotEmpty).join(' · ')), trailing: Text(switch ('${p['status']}') { 'Pending' => 'Chờ xác nhận', 'Confirmed' => 'Đã nhận', _ => 'Từ chối' })),
                ]),
              Section('Chi tiết', children: [
                for (final l in (s['lines'] as List).cast<Map>())
                  ListTile(contentPadding: EdgeInsets.zero, dense: true, title: Text('${l['description']}'), subtitle: Text('${l['orderCode'] ?? ''} · ${dmy(l['date'])}'), trailing: Text(money(numOf(l['amountVnd']) + numOf(l['vatVnd'])))),
              ]),
            ]);
          },
        ),
      );
}
