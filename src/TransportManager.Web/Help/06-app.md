# App tài xế và khách hàng

Một app dùng chung cho ba loại tài khoản: nhân viên, tài xế, khách hàng.

- Bản web của app ở đường dẫn `/app` (trên điện thoại cùng mạng: `http://<địa chỉ máy chủ>:8180/app/`).
- Bản Android cài từ file APK.
- Đăng nhập bằng **số điện thoại** (tài xế, khách hàng) hoặc **tên đăng nhập** (nhân viên).

## Tài xế

| Việc | Cách làm |
|---|---|
| Xem chuyến được giao | *Chuyến của tôi*: chuyến đang chạy và sắp chạy, các điểm lấy / giao theo thứ tự |
| Bắt đầu chuyến | **Bắt đầu chuyến**, nhập số km đồng hồ |
| Đến điểm | **Đã đến**; bấm *Chỉ đường* để mở bản đồ, *Gọi* để gọi người liên hệ |
| Lấy hàng | **Lấy hàng**; không lấy được thì chọn **Không lấy được hàng** và nhập lý do |
| Giao hàng | Chụp ảnh hàng, lấy **chữ ký người nhận**, nhập tên người nhận › **Hoàn thành giao hàng** |
| Giao không được | **Không giao được hàng**, nhập lý do: đơn quay về chờ xếp chuyến |
| Chi phí dọc đường | *Chi phí dọc đường* › chụp hoá đơn, biên lai › **Gửi duyệt** |
| Đổ nhiên liệu | **Ghi đổ dầu**: số lít, số tiền, số km, cửa hàng xăng dầu |
| Kết thúc chuyến | Nhập **số km kết thúc** khi giao điểm cuối |

Vị trí xe được gửi lên khi tài xế mở màn hình chuyến. Trên trình duyệt điện thoại, vị trí chỉ lấy được khi dùng HTTPS; bản Android không bị giới hạn này.

## Khách hàng

| Việc | Cách làm |
|---|---|
| Đặt vận chuyển | **Gửi yêu cầu**: phương thức, nơi lấy, nơi giao, hàng hoá. Đơn ở trạng thái *Chờ xác nhận* đến khi kinh doanh xác nhận |
| Huỷ yêu cầu | Chỉ huỷ được khi đơn còn *Chờ xác nhận*; sau đó vui lòng liên hệ |
| Báo giá | **Đồng ý, đặt vận chuyển** hoặc **Từ chối báo giá** |
| Theo dõi đơn | Hành trình, mốc vận chuyển, vị trí xe khi đang chạy, ảnh và chữ ký giao hàng |
| Chứng từ | File được chia sẻ: biên bản giao nhận, vận đơn, tờ khai… |
| Công nợ | Bảng kê, mã VietQR, **Tôi đã chuyển khoản** |

Khách chỉ thấy đơn, báo giá, bảng kê của công ty mình. File nội bộ (đánh dấu *khách không thấy*) không hiện trên app.

## Cấp tài khoản app

- **Khách hàng**: *Khách hàng & đối tác* › biểu tượng điện thoại trên dòng khách.
- **Tài xế**: *Đội xe & tài xế* › tab Tài xế › biểu tượng điện thoại.

Mật khẩu tạm chỉ hiện một lần; người dùng phải đổi khi đăng nhập lần đầu.
