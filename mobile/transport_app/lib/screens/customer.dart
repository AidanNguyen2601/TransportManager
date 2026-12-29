import '../i18n.dart';
import 'package:flutter/material.dart' hide Thumb;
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
        appBar: AppBar(title: Text([tr('Trang chủ'), tr('Đơn hàng'), tr('Báo giá'), tr('Công nợ'), tr('Tài khoản')][_tab]), actions: const [BellButton()]),
        body: switch (_tab) {
          0 => _Overview(onTab: (i) => setState(() => _tab = i)),
          1 => const _Orders(),
          2 => const _Quotes(),
          3 => _Statements(),
          _ => AccountScreen(),
        },
        floatingActionButton: _tab > 1
            ? null
            : FloatingActionButton.extended(
                icon: Icon(Icons.add),
                label: Text(tr('Gửi hàng')),
                onPressed: () async {
                  final id = await go<String>(context, NewOrderScreen());
                  if (id != null && context.mounted) {
                    setState(() => _tab = 1);
                    await go(context, CustomerOrderScreen(id: id));
                  }
                },
              ),
        bottomNavigationBar: NavigationBar(
          selectedIndex: _tab,
          onDestinationSelected: (i) => setState(() => _tab = i),
          destinations: [
            NavigationDestination(icon: Icon(Icons.home_outlined), selectedIcon: Icon(Icons.home), label: tr('Trang chủ')),
            NavigationDestination(icon: Icon(Icons.inventory_2_outlined), selectedIcon: Icon(Icons.inventory_2), label: tr('Đơn hàng')),
            NavigationDestination(icon: Icon(Icons.request_quote_outlined), selectedIcon: Icon(Icons.request_quote), label: tr('Báo giá')),
            NavigationDestination(icon: Icon(Icons.receipt_long_outlined), selectedIcon: Icon(Icons.receipt_long), label: tr('Công nợ')),
            NavigationDestination(icon: Icon(Icons.person_outline), selectedIcon: Icon(Icons.person), label: tr('Tài khoản')),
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
              Stat('${d['openOrders']}', tr('Đơn đang xử lý'), onTap: () => onTab(1)),
              Stat('${d['waitingQuotes']}', tr('Báo giá chờ trả lời'), color: numOf(d['waitingQuotes']) > 0 ? Colors.orange.shade800 : null, onTap: () => onTab(2)),
              Stat(money(d['outstanding']), overdue > 0 ? trf('Cần thanh toán, quá hạn {0}', [money(overdue)]) : tr('Cần thanh toán'), color: overdue > 0 ? Colors.red.shade700 : null, onTap: () => onTab(3)),
            ]),
            const SizedBox(height: 16),
            Text(tr('Đơn đang vận chuyển'), style: TextStyle(fontWeight: FontWeight.w700, fontSize: 16)),
            const SizedBox(height: 8),
            if (orders.isEmpty) Text(tr('Chưa có đơn nào.'), style: TextStyle(color: Colors.black54)),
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
            Text(trf('{0} kiện · {1} kg · {2} m³', [o['packages'], qty(o['grossKg']), qty(o['cbm'])]), style: const TextStyle(color: Colors.black54, fontSize: 13)),
            Text(
              o['deliveredAt'] != null ? trf('Đã giao {0}', [hm(o['deliveredAt'])]) : o['deliveryDue'] == null ? tr('Chưa hẹn giờ giao') : '${isLate ? tr('Trễ hẹn') : tr('Hẹn giao')} ${hm(o['deliveryDue'])}',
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
          child: TextField(textInputAction: TextInputAction.search, onSubmitted: (s) => setState(() => _search = s.trim()), decoration: InputDecoration(hintText: tr('Tìm số đơn, PO, tên hàng'), prefixIcon: Icon(Icons.search), isDense: true)),
        ),
        Padding(
          padding: EdgeInsets.all(8),
          child: SegmentedButton<bool>(
            segments: [ButtonSegment(value: true, label: Text(tr('Đang xử lý'))), ButtonSegment(value: false, label: Text(tr('Tất cả')))],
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
              if (items.isEmpty) return EmptyState(tr('Không có đơn nào.'), icon: Icons.inventory_2_outlined);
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
    final r = await promptDialog(context, tr('Huỷ yêu cầu'), tr('Lý do'), yes: tr('Huỷ yêu cầu'));
    if (r == null || !context.mounted) return;
    if (await runAction(context, () => api.post('/customer/orders/$id/cancel', {'reason': r}), success: tr('Đã huỷ yêu cầu'))) await reload();
  }

  @override
  Widget build(BuildContext context) => Scaffold(
        appBar: AppBar(title: Text(tr('Chi tiết đơn hàng'))),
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
                InfoRow(tr('Phương thức'), '${o['modeName']}'),
                InfoRow(tr('Từ'), '${o['from']}\n${o['pickupAddress']}'),
                InfoRow(tr('Đến'), '${o['to']}\n${o['deliveryAddress']}'),
                InfoRow(tr('Người nhận'), '${o['consigneeName'] ?? ''} ${o['consigneePhone'] ?? ''}'),
                InfoRow(tr('Hàng'), '${o['cargoDescription']} · ${trf('{0} kiện · {1} kg · {2} m³', [o['packages'], qty(o['grossKg']), qty(o['cbm'])])}'),
                InfoRow(tr('Tính cước'), '${qty(o['chargeableQty'])} ${o['unit']}'),
                InfoRow(tr('Số PO'), o['customerRef'] as String?),
                InfoRow(tr('Hẹn giao'), o['deliveryDue'] == null ? null : '${hm(o['deliveryDue'])}${o['late'] == true ? tr(' (trễ hẹn)') : ''}'),
                InfoRow(tr('Lý do huỷ'), o['cancelReason'] as String?),
                Row(children: [
                  Expanded(child: InfoRow(tr('Mã tra cứu'), '${o['trackingCode']}', strong: true)),
                  IconButton(
                    tooltip: tr('Sao chép mã'),
                    icon: const Icon(Icons.copy, size: 18),
                    onPressed: () async {
                      final m = ScaffoldMessenger.of(context);
                      await Clipboard.setData(ClipboardData(text: '${o['trackingCode']}'));
                      m.showSnackBar(SnackBar(content: Text(tr('Đã sao chép. Gửi mã này cho người nhận để tra cứu.'))));
                    },
                  ),
                ]),
                if (o['status'] == 'Requested') OutlinedButton(onPressed: () => _cancel(context, reload), child: Text(tr('Huỷ yêu cầu'))),
              ]),
              if (live.isNotEmpty)
                Section(tr('Xe đang chở hàng'), children: [
                  InfoRow('Xe', '${live.first['plate']}'),
                  InfoRow(tr('Tài xế'), '${live.first['driverName'] ?? ''}'),
                  InfoRow(tr('Cập nhật'), hm(live.first['positionAt'])),
                  Wrap(spacing: 8, children: [
                    OutlinedButton.icon(onPressed: () => openUri(context, mapPoint(live.first['tripLat'], live.first['tripLng'])), icon: const Icon(Icons.map_outlined), label: Text(tr('Xem vị trí'))),
                    if (live.first['driverPhone'] != null) OutlinedButton.icon(onPressed: () => openUri(context, Uri(scheme: 'tel', path: '${live.first['driverPhone']}')), icon: const Icon(Icons.call), label: Text(tr('Gọi tài xế'))),
                  ]),
                ]),
              if (ship != null)
                Section(tr('Vận chuyển quốc tế'), children: [
                  InfoRow(tr('Vận đơn'), [ship['masterNo'], ship['houseNo']].where((x) => x != null).join(' / ')),
                  InfoRow(tr('Tàu / chuyến bay'), '${ship['vesselFlight'] ?? ''} ${ship['voyage'] ?? ''}'),
                  InfoRow(tr('Khởi hành'), '${hm(ship['atd'] ?? ship['etd'])}${ship['atd'] == null ? tr(' (dự kiến)') : ''}'),
                  InfoRow(tr('Đến'), '${hm(ship['ata'] ?? ship['eta'])}${ship['ata'] == null ? tr(' (dự kiến)') : ''}'),
                  InfoRow('Container', (ship['containers'] as List).join(', ')),
                ]),
              if (docs.isNotEmpty || files.isNotEmpty)
                Section(tr('Chứng từ'), children: [
                  for (final d in docs) ListTile(contentPadding: EdgeInsets.zero, dense: true, leading: const Icon(Icons.description_outlined), title: Text('${d['name']}'), subtitle: Text('${d['fileName']}'), onTap: () => openUri(context, api.fileUri('${d['attachmentId']}'))),
                  for (final f in files) ListTile(contentPadding: EdgeInsets.zero, dense: true, leading: const Icon(Icons.attach_file), title: Text('${f['fileName']}'), onTap: () => openUri(context, api.fileUri('${f['id']}'))),
                ]),
              if (pod.isNotEmpty) Section(tr('Ảnh và chữ ký giao hàng'), children: [Wrap(spacing: 8, runSpacing: 8, children: [for (final p in pod) Thumb('${p['id']}')])]),
              Section(tr('Hành trình'), children: [
                for (final (i, m) in (o['milestones'] as List).cast<Map>().indexed)
                  ListTile(
                    contentPadding: EdgeInsets.zero,
                    dense: true,
                    leading: Icon(m['code'] == 'Exception' ? Icons.warning_amber : i == 0 ? Icons.radio_button_checked : Icons.circle_outlined, size: 20, color: m['code'] == 'Exception' ? Colors.red : i == 0 ? Theme.of(context).colorScheme.primary : Colors.black38),
                    title: Text('${m['name']}', style: TextStyle(fontWeight: i == 0 ? FontWeight.w700 : FontWeight.w400)),
                    subtitle: Text([hm(m['at']), m['place'], m['note']].where((x) => x != null && '$x'.isNotEmpty).join(tr(' · '))),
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
    }, success: tr('Đã gửi yêu cầu. Chúng tôi sẽ xác nhận sớm.'));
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
        appBar: AppBar(title: Text(tr('Yêu cầu vận chuyển'))),
        body: AsyncView<List>(
          load: () async => await api.get('/locations') as List,
          builder: (context, data, _) {
            final locs = data.cast<Map>();
            return ListView(padding: const EdgeInsets.all(12), children: [
              Section(tr('Dịch vụ'), children: [
                Wrap(spacing: 8, runSpacing: 4, children: [
                  for (final m in modes.entries)
                    ChoiceChip(avatar: Icon(modeIcon(m.key), size: 18), label: Text(m.value), selected: _mode == m.key, onSelected: (_) => setState(() { _mode = m.key; _from = _to = null; _dir = _intl ? (_dir == 'Domestic' ? 'Export' : _dir) : 'Domestic'; })),
                ]),
                if (_intl)
                  Padding(
                    padding: EdgeInsets.only(top: 10),
                    child: SegmentedButton<String>(segments: [ButtonSegment(value: 'Export', label: Text(tr('Xuất khẩu'))), ButtonSegment(value: 'Import', label: Text(tr('Nhập khẩu')))], selected: {_dir}, onSelectionChanged: (s) => setState(() => _dir = s.first)),
                  ),
              ]),
              Section(tr('Lấy hàng'), children: [
                const SizedBox(height: 4),
                _place(locs, _intl ? tr('Cảng / sân bay / cửa khẩu đi') : tr('Kho có sẵn (không bắt buộc)'), _from, (v) => setState(() => _from = v)),
                _text(_pickup, tr('Địa chỉ lấy hàng'), lines: 2),
                _pair(_text(_pickName, tr('Người giao')), _text(_pickPhone, tr('Điện thoại'), phone: true)),
                const SizedBox(height: 12),
                DateTimeField(label: tr('Giờ lấy hàng'), value: _at, onChanged: (d) => setState(() => _at = d)),
              ]),
              Section(tr('Giao hàng'), children: [
                const SizedBox(height: 4),
                _place(locs, _intl ? tr('Cảng / sân bay / cửa khẩu đến') : tr('Kho có sẵn (không bắt buộc)'), _to, (v) => setState(() => _to = v)),
                _text(_drop, tr('Địa chỉ giao hàng'), lines: 2),
                _pair(_text(_dropName, tr('Người nhận')), _text(_dropPhone, tr('Điện thoại'), phone: true)),
                const SizedBox(height: 12),
                DateTimeField(label: tr('Cần giao trước'), value: _due, onChanged: (d) => setState(() => _due = d)),
              ]),
              Section(tr('Hàng hoá'), children: [
                _text(_cargo, tr('Tên hàng')),
                _pair(_text(_packs, tr('Số kiện'), number: true), _text(_kg, tr('Tổng kg'), number: true)),
                _pair(_text(_cbm, tr('Tổng m³'), number: true), _mode == 'SeaFcl' ? _text(_cont, tr('Số container 40HC'), number: true) : _text(_po, tr('Số PO'))),
                if (_mode == 'SeaFcl') _text(_po, tr('Số PO')),
                _text(_note, tr('Ghi chú'), lines: 2),
              ]),
              BusyButton(label: tr('Gửi yêu cầu'), onPressed: _send),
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
          if (items.isEmpty) return EmptyState(tr('Chưa có báo giá.'), icon: Icons.request_quote_outlined);
          return ListView(padding: const EdgeInsets.all(12), children: [
            for (final q in items)
              Card(
                margin: const EdgeInsets.only(bottom: 10),
                child: ListTile(
                  leading: Icon(modeIcon(q['mode'])),
                  title: Text('${q['code']} · ${money(q['totalVnd'])}', style: const TextStyle(fontWeight: FontWeight.w700)),
                  subtitle: Text('${q['from']} → ${q['to']}\n${trf('Hiệu lực đến {0}', [dmy(q['validUntil'])])}'),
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
        appBar: AppBar(title: Text(tr('Báo giá'))),
        body: AsyncView<Map>(
          load: () async => await api.get('/customer/quotes/$id') as Map,
          builder: (context, q, reload) => ListView(padding: const EdgeInsets.all(12), children: [
            Section('${q['code']}', action: Tag(quoteStatus(q['status']).$1, quoteStatus(q['status']).$2), children: [
              InfoRow(tr('Dịch vụ'), '${q['modeName']}'),
              InfoRow(tr('Tuyến'), '${q['from']} → ${q['to']}'),
              InfoRow(tr('Hàng'), '${q['cargoDescription']} · ${qty(q['grossKg'])} kg · ${qty(q['cbm'])} m³'),
              InfoRow(tr('Tính cước'), '${qty(q['chargeableQty'])} ${q['unit']}'),
              InfoRow(tr('Thời gian'), q['transitDays'] == null ? null : trf('{0} ngày', [q['transitDays']])),
              InfoRow(tr('Hiệu lực đến'), dmy(q['validUntil'])),
            ]),
            Section(tr('Chi phí'), children: [
              for (final l in (q['lines'] as List).cast<Map>())
                Padding(
                  padding: const EdgeInsets.symmetric(vertical: 6),
                  child: Row(crossAxisAlignment: CrossAxisAlignment.start, children: [
                    Expanded(child: Text('${l['description']}\n${qty(l['quantity'])} ${l['unit']} × ${qty(l['unitPrice'])} ${l['currency']}')),
                    Text(money(numOf(l['amountVnd']) + numOf(l['vatVnd'])), style: const TextStyle(fontWeight: FontWeight.w600)),
                  ]),
                ),
              const Divider(),
              Row(children: [Expanded(child: Text(tr('Tổng gồm VAT'), style: TextStyle(fontWeight: FontWeight.w700))), Text(money(q['totalVnd']), style: const TextStyle(fontWeight: FontWeight.w700, fontSize: 18))]),
              if (q['terms'] != null) Padding(padding: const EdgeInsets.only(top: 10), child: Text('${q['terms']}', style: const TextStyle(color: Colors.black54, fontSize: 13))),
            ]),
            if (q['status'] == 'Sent') ...[
              BusyButton(
                label: tr('Đồng ý, đặt vận chuyển'),
                icon: Icons.check,
                onPressed: () async {
                  if (!await confirmDialog(context, trf('Đồng ý báo giá {0} và tạo đơn hàng?', [money(q['totalVnd'])]))) return;
                  if (!context.mounted) return;
                  String? order;
                  if (await runAction(context, () async => order = '${(await api.post('/customer/quotes/$id/accept') as Map)['orderId']}', success: tr('Đã tạo đơn hàng')) && context.mounted) {
                    await reload();
                    if (context.mounted) await go(context, CustomerOrderScreen(id: order!));
                  }
                },
              ),
              const SizedBox(height: 8),
              OutlinedButton(
                onPressed: () async {
                  final r = await promptDialog(context, tr('Từ chối báo giá'), tr('Lý do (không bắt buộc)'));
                  if (r != null && context.mounted && await runAction(context, () => api.post('/customer/quotes/$id/reject', {'reason': r}))) await reload();
                },
                child: Text(tr('Từ chối')),
              ),
            ],
            if (q['orderId'] != null) BusyButton(label: tr('Mở đơn hàng'), onPressed: () async => go(context, CustomerOrderScreen(id: '${q['orderId']}'))),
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
          if (items.isEmpty) return EmptyState(tr('Chưa có bảng kê.'), icon: Icons.receipt_long_outlined);
          return ListView(padding: const EdgeInsets.all(12), children: [
            for (final s in items)
              Card(
                margin: const EdgeInsets.only(bottom: 10),
                child: ListTile(
                  title: Text('${s['code']} · ${money(s['total'])}', style: const TextStyle(fontWeight: FontWeight.w700)),
                  subtitle: Text(numOf(s['remaining']) > 0 ? '${trf('Còn {0}, hạn {1}', [money(s['remaining']), dmy(s['dueDate'])])}${s['hasPending'] == true ? tr('\nĐang chờ đối soát') : ''}' : trf('Ngày {0}', [dmy(s['date'])])),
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
    final ref = await promptDialog(context, trf('Đã chuyển {0}', [money(s['remaining'])]), tr('Mã giao dịch ngân hàng (không bắt buộc)'), yes: tr('Báo đã chuyển'));
    if (ref == null || !context.mounted) return;
    if (await runAction(context, () => api.post('/customer/statements/$id/report-payment', {'amount': s['remaining'], 'reference': ref}), success: tr('Đã gửi. Kế toán sẽ đối soát và xác nhận.'))) await reload();
  }

  @override
  Widget build(BuildContext context) => Scaffold(
        appBar: AppBar(title: Text(tr('Bảng kê'))),
        body: AsyncView<Map>(
          load: () async => await api.get('/customer/statements/$id') as Map,
          builder: (context, s, reload) {
            final qr = s['qr'] as Map?;
            final pays = (s['payments'] as List).cast<Map>();
            final pending = pays.any((p) => p['status'] == 'Pending');
            final st = statementStatus(s['status'], s['overdue'] == true);
            return ListView(padding: const EdgeInsets.all(12), children: [
              Section('${s['code']}', action: Tag(st.$1, st.$2), children: [
                InfoRow(tr('Ngày'), dmy(s['date'])),
                InfoRow(tr('Hạn thanh toán'), dmy(s['dueDate'])),
                InfoRow(tr('Số hoá đơn'), s['externalInvoiceNo'] as String?),
                InfoRow(tr('Tổng gồm VAT'), money(s['total'])),
                InfoRow(tr('Đã trả'), money(s['paid'])),
                InfoRow(tr('Còn lại'), money(s['remaining']), strong: true),
              ]),
              if (qr != null)
                Section(tr('Thanh toán bằng mã VietQR'), children: [
                  Center(child: AuthImage(api.apiUrl('/customer/statements/$id/qr.png'), size: 230, fit: BoxFit.contain)),
                  InfoRow(tr('Ngân hàng'), '${qr['bankName']} · ${qr['accountNo']}'),
                  InfoRow(tr('Chủ tài khoản'), '${qr['accountName']}'),
                  InfoRow(tr('Nội dung'), '${qr['content']}', strong: true),
                  const SizedBox(height: 8),
                  pending ? Text(tr('Khoản chuyển của bạn đang chờ kế toán xác nhận.'), style: TextStyle(color: Colors.black54)) : BusyButton(label: tr('Tôi đã chuyển khoản'), onPressed: () => _report(context, s, reload)),
                ]),
              if (pays.isNotEmpty)
                Section(tr('Các lần thanh toán'), children: [
                  for (final p in pays) ListTile(contentPadding: EdgeInsets.zero, dense: true, title: Text(money(p['amount'])), subtitle: Text([dmy(p['paidOn']), p['reference'], p['rejectReason']].where((x) => x != null && '$x'.isNotEmpty).join(tr(' · '))), trailing: Text(switch ('${p['status']}') { 'Pending' => tr('Chờ xác nhận'), 'Confirmed' => tr('Đã nhận'), _ => tr('Từ chối') })),
                ]),
              Section(tr('Chi tiết'), children: [
                for (final l in (s['lines'] as List).cast<Map>())
                  ListTile(contentPadding: EdgeInsets.zero, dense: true, title: Text('${l['description']}'), subtitle: Text('${l['orderCode'] ?? ''} · ${dmy(l['date'])}'), trailing: Text(money(numOf(l['amountVnd']) + numOf(l['vatVnd'])))),
              ]),
            ]);
          },
        ),
      );
}
