import 'package:flutter/material.dart';

(String, Color) orderStatus(dynamic s) => switch ('$s') {
      'Requested' => ('Chờ xác nhận', Colors.orange.shade800),
      'Confirmed' => ('Đã xác nhận', Colors.blue.shade700),
      'Planned' => ('Đã xếp lịch', Colors.indigo),
      'InTransit' => ('Đang vận chuyển', Colors.teal.shade700),
      'Delivered' || 'Completed' => ('Đã giao', Colors.green.shade700),
      _ => ('Đã huỷ', Colors.grey.shade700),
    };

(String, Color) tripStatus(dynamic s) => switch ('$s') {
      'Planned' => ('Chưa giao xe', Colors.orange.shade800),
      'Assigned' => ('Chưa chạy', Colors.blue.shade700),
      'InProgress' => ('Đang chạy', Colors.teal.shade700),
      'Completed' => ('Hoàn thành', Colors.green.shade700),
      _ => ('Đã huỷ', Colors.grey.shade700),
    };

(String, Color) stopStatus(dynamic s) => switch ('$s') {
      'Pending' => ('Chưa đến', Colors.grey.shade700),
      'Arrived' => ('Đã đến', Colors.blue.shade700),
      'Done' => ('Xong', Colors.green.shade700),
      _ => ('Không thành công', Colors.red.shade700),
    };

(String, Color) expenseStatus(dynamic s) => switch ('$s') {
      'Pending' => ('Chờ duyệt', Colors.orange.shade800),
      'Approved' => ('Đã duyệt', Colors.green.shade700),
      _ => ('Từ chối', Colors.red.shade700),
    };

(String, Color) quoteStatus(dynamic s) => switch ('$s') {
      'Sent' => ('Chờ trả lời', Colors.orange.shade800),
      'Accepted' => ('Đã đồng ý', Colors.green.shade700),
      'Rejected' => ('Đã từ chối', Colors.grey.shade700),
      _ => ('Hết hạn', Colors.grey.shade700),
    };

(String, Color) statementStatus(dynamic s, bool overdue) => switch ('$s') {
      'Paid' => ('Đã thanh toán', Colors.green.shade700),
      _ when overdue => ('Quá hạn', Colors.red.shade700),
      'PartiallyPaid' => ('Trả một phần', Colors.blue.shade700),
      _ => ('Chờ thanh toán', Colors.orange.shade800),
    };

const modes = {
  'Ftl': 'Nguyên chuyến (FTL)',
  'Ltl': 'Hàng ghép (LTL)',
  'SeaFcl': 'Biển FCL',
  'SeaLcl': 'Biển LCL',
  'Air': 'Hàng không',
  'CrossBorder': 'Bộ qua biên giới',
  'Express': 'Phát nhanh quốc tế',
};

IconData modeIcon(dynamic m) => switch ('$m') {
      'SeaFcl' || 'SeaLcl' => Icons.directions_boat_outlined,
      'Air' => Icons.flight,
      'Express' => Icons.rocket_launch_outlined,
      'CrossBorder' => Icons.public,
      _ => Icons.local_shipping_outlined,
    };
