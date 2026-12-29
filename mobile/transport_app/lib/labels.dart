import 'i18n.dart';
import 'package:flutter/material.dart';

(String, Color) orderStatus(dynamic s) => switch ('$s') {
      'Requested' => (tr('Chờ xác nhận'), Colors.orange.shade800),
      'Confirmed' => (tr('Đã xác nhận'), Colors.blue.shade700),
      'Planned' => (tr('Đã xếp lịch'), Colors.indigo),
      'InTransit' => (tr('Đang vận chuyển'), Colors.teal.shade700),
      'Delivered' || 'Completed' => (tr('Đã giao'), Colors.green.shade700),
      _ => (tr('Đã huỷ'), Colors.grey.shade700),
    };

(String, Color) tripStatus(dynamic s) => switch ('$s') {
      'Planned' => (tr('Chưa giao xe'), Colors.orange.shade800),
      'Assigned' => (tr('Chưa chạy'), Colors.blue.shade700),
      'InProgress' => (tr('Đang chạy'), Colors.teal.shade700),
      'Completed' => (tr('Hoàn thành'), Colors.green.shade700),
      _ => (tr('Đã huỷ'), Colors.grey.shade700),
    };

(String, Color) stopStatus(dynamic s) => switch ('$s') {
      'Pending' => (tr('Chưa đến'), Colors.grey.shade700),
      'Arrived' => (tr('Đã đến'), Colors.blue.shade700),
      'Done' => ('Xong', Colors.green.shade700),
      _ => (tr('Không thành công'), Colors.red.shade700),
    };

(String, Color) expenseStatus(dynamic s) => switch ('$s') {
      'Pending' => (tr('Chờ duyệt'), Colors.orange.shade800),
      'Approved' => (tr('Đã duyệt'), Colors.green.shade700),
      _ => (tr('Từ chối'), Colors.red.shade700),
    };

(String, Color) quoteStatus(dynamic s) => switch ('$s') {
      'Sent' => (tr('Chờ trả lời'), Colors.orange.shade800),
      'Accepted' => (tr('Đã đồng ý'), Colors.green.shade700),
      'Rejected' => (tr('Đã từ chối'), Colors.grey.shade700),
      _ => (tr('Hết hạn'), Colors.grey.shade700),
    };

(String, Color) statementStatus(dynamic s, bool overdue) => switch ('$s') {
      'Paid' => (tr('Đã thanh toán'), Colors.green.shade700),
      _ when overdue => (tr('Quá hạn'), Colors.red.shade700),
      'PartiallyPaid' => (tr('Trả một phần'), Colors.blue.shade700),
      _ => (tr('Chờ thanh toán'), Colors.orange.shade800),
    };

Map<String, String> get modes => {
  'Ftl': tr('Nguyên chuyến (FTL)'),
  'Ltl': tr('Hàng ghép (LTL)'),
  'SeaFcl': tr('Biển FCL'),
  'SeaLcl': tr('Biển LCL'),
  'Air': tr('Hàng không'),
  'CrossBorder': tr('Bộ qua biên giới'),
  'Express': tr('Phát nhanh quốc tế'),
};

IconData modeIcon(dynamic m) => switch ('$m') {
      'SeaFcl' || 'SeaLcl' => Icons.directions_boat_outlined,
      'Air' => Icons.flight,
      'Express' => Icons.rocket_launch_outlined,
      'CrossBorder' => Icons.public,
      _ => Icons.local_shipping_outlined,
    };
