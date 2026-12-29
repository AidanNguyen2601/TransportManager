# Kịch bản: vận chuyển trong nước

Ba kịch bản dưới đây đi qua toàn bộ vòng đời một lô hàng nội địa: từ báo giá, nhận đơn, xếp xe, giao hàng đến ghi doanh thu và chi phí. Làm lần lượt bằng các tài khoản dùng thử.

## Kịch bản 1: Báo giá → đơn hàng → chuyến xe nhà → giao hàng

**Tình huống:** Công ty TNHH Nội thất Gỗ Việt (KH004) cần chở 500 kg hàng ghép từ Kho Thủ Đức ra Kho Long Biên.

### Bước 1. Lập và gửi báo giá (tài khoản `kinhdoanh`)

1. *Kinh doanh › Báo giá* › **Tạo báo giá**.
2. Chọn khách KH004, phương thức **Hàng ghép (LTL)**, nơi đi *Kho Thủ Đức*, nơi đến *Kho Long Biên*, nhập 500 kg và 2 m³.
3. Hệ thống tự tính **khối lượng tính cước** (LTL: số lớn hơn giữa kg thực và m³ × 333) và gợi ý giá theo **Bảng giá**. Bấm **Lấy theo bảng giá** để đưa vào dòng phí; sửa nếu cần.
4. **Lưu**, rồi **Gửi khách**. Khách thấy báo giá trên app.

> Giá được chọn theo vùng đi → vùng đến. Giá riêng của khách được ưu tiên hơn giá chung; bậc số lượng cao nhất phù hợp được áp dụng.

### Bước 2. Khách đồng ý, tạo đơn

- Khách bấm **Đồng ý, đặt vận chuyển** trên app (hoặc **Từ chối báo giá**), **hoặc** nhân viên bấm **Khách đồng ý, tạo đơn** trên báo giá.
- Hệ thống tạo đơn hàng với dòng doanh thu lấy từ báo giá.

### Bước 3. Xác nhận đơn

1. Mở đơn (*Kinh doanh › Đơn hàng*), kiểm tra hàng hoá, giờ lấy, hẹn giao.
2. Bấm **Xác nhận đơn**.
3. Nếu công nợ của khách vượt **hạn mức nợ**, hệ thống hỏi *Vẫn xác nhận đơn?*. Chỉ người có quyền tài chính mới xác nhận vượt hạn mức.

### Bước 4. Ghép chuyến, giao xe (tài khoản `dieuphoi`)

1. *Vận tải › Điều phối*: danh sách bên trái là các đơn chờ xếp xe.
2. Chọn một hoặc nhiều đơn cùng tuyến.
3. Chọn **Xe nhà**, chọn **Xe** và **Tài xế**, giờ **Khởi hành** và **Kết thúc dự kiến**, rồi bấm **Lập chuyến**.
4. Hệ thống chặn khi:
   - xe quá tải trọng hoặc thể tích thùng;
   - xe hoặc tài xế có giấy tờ hết hạn;
   - **trùng lịch xe hoặc tài xế** với chuyến khác (chặn cả ở mức database).

### Bước 5. Chạy chuyến (app tài xế `0904000001`)

1. Tài xế mở app › *Chuyến của tôi* › chuyến vừa lập › **Bắt đầu chuyến** (nhập số km đồng hồ).
2. Tại điểm lấy hàng: **Đã đến** › **Xong**. Đơn chuyển *Đang vận chuyển*, khách được báo trên app.
3. Tại điểm giao: chụp ảnh hàng và lấy **chữ ký người nhận**, nhập tên người nhận, bấm **Hoàn thành giao hàng**. Phải có ít nhất một ảnh hoặc chữ ký.
4. Chi phí dọc đường (cầu đường, bốc xếp…): *Chi phí dọc đường* › chụp hoá đơn › **Gửi duyệt**.

> Điều phối cũng cập nhật được điểm dừng trên web (*Chuyến xe* › mở chuyến › **Đã đến** / **Xong** / **Không được**).

### Bước 6. Duyệt chi phí, chốt đơn

1. `dieuphoi`: *Vận tải › Chi phí tài xế* › **Duyệt** hoặc **Từ chối** (nhập lý do). Khoản đã duyệt tự vào chi phí của chuyến.
2. `ketoan` mở đơn › tab **Doanh thu & chi phí** để xem lãi lỗ từng đơn:
   - doanh thu của đơn;
   - chi phí riêng của đơn;
   - chi phí chung của chuyến, chia theo kg giữa các đơn trên chuyến.
3. Bấm **Hoàn tất** khi đủ số liệu. Đơn chưa có doanh thu thì không hoàn tất được.

**Kết quả mong đợi:** đơn ở trạng thái *Hoàn tất*, có ảnh và chữ ký giao hàng ở tab *File*, lãi gộp hiện ở báo cáo *Lãi gộp theo khách hàng*.

## Kịch bản 2: Thuê xe ngoài

**Tình huống:** xe nhà kín lịch, thuê Nhà xe Hoàng Phát chở một đơn nguyên chuyến (FTL).

1. `dieuphoi` › *Điều phối*: chọn đơn, chuyển từ **Xe nhà** sang **Thuê xe ngoài**, chọn **Nhà xe**.
2. Nhập **Biển số**, **Tài xế**, **Điện thoại** của nhà xe và **Cước thuê, chưa VAT**, rồi bấm **Lập chuyến**.
3. Hệ thống tự tạo **dòng chi phí** cho nhà xe. Khoản này vào *Phải trả* để kế toán lập bảng kê trả nhà xe.
4. Điều phối cập nhật điểm dừng trên web, vì tài xế nhà xe không dùng app.

> Huỷ chuyến thuê ngoài thì dòng chi phí cước thuê tự xoá, trừ khi đã lên bảng kê phải trả.

## Kịch bản 3: Giao không thành công

1. Tại điểm giao, tài xế (hoặc điều phối) bấm **Không được** và nhập lý do, ví dụ *người nhận vắng mặt*.
2. Đơn quay về danh sách **chờ xếp chuyến** để điều phối lập chuyến giao lại.
3. Mốc *Giao không thành công* hiện trong hành trình của đơn. Khách thấy mốc này trên app và trang tra cứu.

## Tra cứu công khai

Mỗi đơn có **mã tra cứu** (ví dụ `VCABCD234567`). Người nhận vào `/track`, nhập mã để xem hành trình mà không cần đăng nhập. Trang tra cứu không hiện giá cước hay thông tin công nợ.
