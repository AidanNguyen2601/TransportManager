# Báo cáo và trang tổng quan

## Báo cáo chuẩn

Menu **Báo cáo** liệt kê 18 báo cáo chuẩn và trang *Tổng quan tháng*. Doanh thu, chi phí chưa gồm VAT, tính theo **đơn giao trong kỳ**.

| Nhóm | Báo cáo |
|---|---|
| Kinh doanh | Doanh thu, chi phí, lãi gộp theo tháng · Lãi gộp theo khách hàng · theo phương thức · Doanh số theo nhân viên kinh doanh · Sản lượng và doanh thu theo tuyến · Đơn lãi thấp (dưới 5%) · Tỷ lệ chốt báo giá |
| Vận hành | Giao đúng hẹn theo khách hàng · Đơn trễ hẹn chi tiết · Sản lượng đơn hàng theo phương thức |
| Đội xe | Hiệu suất xe · Chuyến và chi phí theo tài xế · Chi phí tài xế theo loại · Thuê xe ngoài theo nhà xe |
| Quốc tế | Lô quốc tế theo hãng vận chuyển |
| Tài chính | Tuổi nợ phải thu · Tuổi nợ phải trả · Tiền đã thu, đã chi theo tháng |

Cách dùng:

1. Chọn kỳ nhanh (*Tháng này, Tháng trước, Quý này, Năm nay, 12 tháng gần nhất*) hoặc nhập từ ngày, đến ngày.
2. Bấm tiêu đề cột để sắp xếp. Dòng **Tổng** luôn ở cuối.
3. **Xuất Excel** (cần quyền *Xuất Excel báo cáo và danh sách*): file .xlsx giữ dạng số để cộng, lọc tiếp trong Excel. Mỗi lần xuất được ghi vào nhật ký thao tác.

**Phạm vi dữ liệu:** báo cáo kinh doanh và công nợ phải thu chỉ gồm khách trong phạm vi của người xem. Ví dụ `truongkd` chỉ thấy khách của phòng kinh doanh. Báo cáo đội xe và quốc tế không giới hạn theo phạm vi.

## Báo cáo động (SQL)

Người có quyền **Tạo báo cáo động bằng câu lệnh SQL** (mặc định chỉ Quản trị) vào *Báo cáo* › **Thiết kế báo cáo động**.

### Bộ dữ liệu

Câu lệnh chỉ đọc được các bộ dữ liệu trong schema `report`. Danh sách cột hiện ở khung bên phải màn hình thiết kế.

| Bộ dữ liệu | Nội dung |
|---|---|
| `report.don_hang` | Đơn hàng: khách, phương thức, tuyến, kg, m³, hẹn giao, trễ hẹn, nhân viên kinh doanh |
| `report.doanh_thu_chi_phi` | Từng khoản doanh thu / chi phí gắn với đơn, lô, chuyến |
| `report.chuyen_xe` | Chuyến xe nhà và thuê ngoài: xe, tài xế, giờ chạy, km, cước thuê |
| `report.khach_hang_doi_tac` | Khách hàng, nhà cung cấp, hạn mức nợ, nhân viên phụ trách |
| `report.bang_ke`, `report.thanh_toan` | Công nợ phải thu, phải trả và các lần thanh toán |
| `report.lo_hang` | Lô quốc tế: hãng, vận đơn, cảng, ngày đi / đến, số container |
| `report.bao_gia` | Báo giá và trạng thái |
| `report.chi_phi_tai_xe`, `report.nhien_lieu`, `report.xe` | Đội xe |

Hàm tiện ích: `report.ngay_vn(thời_điểm)`, `report.gio_vn(thời_điểm)` đổi sang giờ Việt Nam; `report.hom_nay()` là ngày hôm nay.

### Ví dụ

```sql
SELECT d.doi_tac AS khach_hang,
       count(DISTINCT d.so_don) AS so_don,
       sum(d.so_tien_vnd) AS doanh_thu,
       d.sales_user_id
FROM report.doanh_thu_chi_phi d
WHERE d.loai = 'Doanh thu' AND d.ngay BETWEEN @tu_ngay AND @den_ngay
GROUP BY d.doi_tac, d.sales_user_id
ORDER BY doanh_thu DESC
```

### Quy tắc

- **Tham số** viết dạng `@ten`, hệ thống tự nhận và tạo ô nhập. Tên có chữ `ngay` mặc định là kiểu ngày.
- **Định dạng cột**: cột có tên chứa `tien`, `doanh_thu`, `chi_phi`, `lai`, `cuoc`, `tong` hiện dạng tiền; cột chứa `ty_le` hiện dạng phần trăm.
- **Cột `sales_user_id`**: thêm cột này để người bị giới hạn phạm vi dữ liệu cũng xem được báo cáo. Hệ thống lọc theo cột này rồi ẩn nó đi. Thiếu cột này thì chỉ người có phạm vi *Toàn công ty* xem được.
- **Ai được xem**: chọn vai trò được xem báo cáo. Không chọn vai trò nào nghĩa là mọi người có quyền xem báo cáo.
- **Giới hạn**:
  - chỉ một câu `SELECT` (hoặc `WITH … SELECT`);
  - chạy chỉ đọc, tối đa 15 giây, 5.000 dòng;
  - không đọc được bảng người dùng, mật khẩu, nhật ký.
- **Chạy thử** trước khi **Lưu**. Báo cáo đang dùng hiện trong danh mục báo cáo, nhóm theo ô *Nhóm*.

## Trang tổng quan theo widget

Trang **Tổng quan** › **Tuỳ chỉnh**:

- **Thêm widget**:
  - widget dựng sẵn: chỉ số chính, việc cần xử lý, đơn đang vận chuyển, biểu đồ doanh thu – chi phí 6 tháng, lối tắt, ghi chú cá nhân;
  - báo cáo chuẩn (số liệu tháng này);
  - báo cáo động.
- Kéo thả khung để đổi vị trí; chọn độ rộng (1/4 hàng đến cả hàng); đổi tiêu đề; xoá.
- **Xong** để lưu cho riêng mình. **Về mặc định** để bỏ tuỳ chỉnh.
- Người có quyền Thiết lập: **Đặt làm mặc định công ty**. Widget nào người xem không có quyền sẽ tự ẩn.
