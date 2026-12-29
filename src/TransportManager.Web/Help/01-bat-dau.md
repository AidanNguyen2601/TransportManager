# Bắt đầu sử dụng

Hệ thống quản lý vận chuyển gồm hai phần:

- **Web cho nhân viên**: kinh doanh, điều phối, chứng từ quốc tế, kế toán, đội xe, giám đốc, quản trị.
- **App** (điện thoại hoặc trình duyệt, đường dẫn `/app`) cho **tài xế**, **khách hàng** và nhân viên muốn xem nhanh.

## Tài khoản dùng thử

Mật khẩu chung `Demo@2026` (riêng `admin` dùng mật khẩu quản trị được cấp khi cài đặt).

| Tài khoản | Vai trò | Dùng để thử |
|---|---|---|
| `giamdoc` | Giám đốc | Xem toàn bộ, báo cáo, trang tổng quan |
| `kinhdoanh` | Kinh doanh | Báo giá, đơn hàng của khách mình phụ trách |
| `kinhdoanh2` | Kinh doanh | Chỉ thấy khách KH003: thử phân quyền theo phạm vi dữ liệu |
| `truongkd` | Trưởng phòng kinh doanh | Thấy khách của cả phòng, được xem và xuất báo cáo |
| `dieuphoi` | Điều phối | Ghép chuyến, giao xe, duyệt chi phí tài xế |
| `chungtu` | Chứng từ quốc tế | Lô hàng, container, chứng từ, hải quan |
| `ketoan` | Kế toán | Doanh thu, chi phí, bảng kê, thanh toán |
| `doixe` | Đội xe | Xe, tài xế, bảo dưỡng, nhiên liệu |
| `0903000001`, `0903000002` | Khách hàng (app) | Đặt đơn, xem báo giá, công nợ |
| `0904000001` … `0904000003` | Tài xế (app) | Chạy chuyến, chụp ảnh giao hàng, ghi chi phí |

Dữ liệu mẫu (tên công ty, người, biển số, chứng từ, file đính kèm) đều là giả.

## Màn hình chính

- **Menu chính** ở bên trái (đổi sang bên phải, trên cùng hoặc dưới cùng ở *Thiết lập › Giao diện*; menu dưới cùng tiện khi dùng điện thoại: bấm một nhóm để mở danh sách chức năng).
  - Bấm tiêu đề nhóm (Kinh doanh, Vận tải…) để thu gọn hoặc mở rộng nhóm đó.
  - Nút ở đầu menu: thu gọn tất cả, mở rộng tất cả, thu nhỏ menu còn biểu tượng.
- **Thanh trên cùng**: đổi sáng / tối, đổi ngôn ngữ (VI / EN), thông báo, hồ sơ cá nhân.
- **Trang Tổng quan**: bấm **Tuỳ chỉnh** để thêm, xoá, kéo thả, đổi độ rộng các widget (chỉ số chính, việc cần xử lý, biểu đồ, báo cáo…).

## Phím tắt

| Phím | Tác dụng |
|---|---|
| `Alt + M` | Thu nhỏ / mở rộng menu chính |
| `Alt + [` | Thu gọn tất cả nhóm menu |
| `Alt + ]` | Mở rộng tất cả nhóm menu |
| `Alt + T` | Đổi giao diện sáng / tối |
| `Alt + /` | Xem danh sách phím tắt |

## Bảng danh sách (lưới)

Mọi danh sách chính (đơn hàng, chuyến xe, báo giá, bảng kê…) dùng chung một kiểu lưới:

- **Số dòng mỗi trang**: chọn 20, 50 hoặc 100 ở chân bảng.
- **Ẩn / hiện cột**: bấm biểu tượng cột ở góc dưới bên phải. Có cột mặc định ẩn (ví dụ Email, Ghi chú) để bật khi cần.
- **Đổi thứ tự cột**: kéo tiêu đề cột thả sang vị trí khác.
- **Đổi độ rộng cột**: kéo mép phải của tiêu đề cột.
- **Khôi phục mặc định**: trong menu chọn cột.

Các lựa chọn được nhớ riêng cho từng người, đăng nhập máy khác vẫn giữ.

## Giao diện và ngôn ngữ

*Thiết lập › Giao diện* (hoặc menu tài khoản › Giao diện):

- Vị trí menu (trái, phải, trên cùng, dưới cùng), màu chủ đạo, font chữ, cỡ chữ, sáng / tối / theo máy tính.
- Ngôn ngữ: Tiếng Việt hoặc English. Dữ liệu nhập (tên khách, địa chỉ, ghi chú) giữ nguyên ngôn ngữ gốc.
- Thay đổi hiện ngay để xem thử, bấm **Lưu** để giữ lại.
- Người có quyền Thiết lập có thể **đặt làm mặc định cho công ty**: ai chưa tự chọn sẽ dùng giao diện này.

## Trạng thái đơn hàng

| Trạng thái | Ý nghĩa |
|---|---|
| Chờ xác nhận | Khách tạo trên app, hoặc nhân viên vừa tạo |
| Đã xác nhận | Kinh doanh đã nhận đơn, chờ xếp xe / lập lô |
| Đã xếp lịch | Đã vào chuyến xe hoặc lô quốc tế |
| Đang vận chuyển | Đã lấy hàng |
| Đã giao | Giao xong, chờ đủ doanh thu, chi phí |
| Hoàn tất | Đã chốt doanh thu, chi phí |
| Đã huỷ | Có lý do huỷ |
