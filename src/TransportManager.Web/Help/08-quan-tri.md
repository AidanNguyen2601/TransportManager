# Quản trị và phân quyền

## Mô hình phân quyền

Quyền của một nhân viên được ghép từ bốn lớp:

| Lớp | Ở đâu | Ý nghĩa |
|---|---|---|
| **Nhóm quyền (vai trò)** | *Thiết lập › Vai trò & quyền* | Tập quyền dùng chung: Kinh doanh, Điều phối, Kế toán… Một người có nhiều vai trò thì quyền là hợp của các vai trò |
| **Người dùng** | *Thiết lập › Nhân viên* › sửa › *Quyền riêng & phạm vi dữ liệu* | **Cấp thêm** quyền vai trò không có, hoặc **Chặn** quyền dù vai trò có |
| **Tính năng** | Danh sách 22 quyền | Xem / quản lý theo phân hệ, cộng quyền riêng cho thao tác nhạy cảm: huỷ đơn, duyệt chi phí tài xế, xác nhận tiền, xuất Excel, tạo báo cáo SQL |
| **Vùng dữ liệu** | Trên vai trò, hoặc đặt riêng cho người | Toàn công ty / Phòng ban (gồm phòng ban con) / Chỉ của tôi |

**Quyền thực tế** = quyền của các vai trò + quyền cấp thêm − quyền bị chặn. Form sửa nhân viên hiện ngay số quyền thực tế để kiểm tra.

### Vùng dữ liệu

- Áp cho **dữ liệu kinh doanh**: khách hàng, báo giá, đơn hàng, công nợ phải thu, báo cáo kinh doanh.
- Căn cứ là **nhân viên phụ trách** khách hàng hoặc đơn hàng. Ô *Nhân viên phụ trách* nằm trong form khách hàng; để trống thì người tạo là người phụ trách.
- Các mức:
  - *Chỉ của tôi*: khách và đơn mình phụ trách.
  - *Phòng ban*: khách và đơn do người trong phòng ban mình (gồm phòng ban con) phụ trách.
  - *Toàn công ty*: không giới hạn.
- Nhiều vai trò thì lấy **phạm vi rộng nhất**. Phạm vi đặt riêng cho người dùng ghi đè phạm vi của vai trò.
- Điều phối, đội xe, chứng từ quốc tế là vận hành chung, không giới hạn theo vùng.
- Nhà cung cấp (nhà xe, hãng tàu) không giới hạn theo vùng.

Thử nhanh:

- Đăng nhập `kinhdoanh2`: chỉ thấy khách KH003.
- Đăng nhập `truongkd`: thấy khách của cả phòng kinh doanh.

### Hiệu lực của thay đổi

Lưu thay đổi vai trò, quyền riêng, phạm vi hoặc phòng ban của một người, hệ thống buộc người đó đăng nhập lại (trong khoảng 1 phút) để nhận quyền mới. Không ai tự bỏ được quyền *Quản lý người dùng* của chính mình.

## Nhật ký thao tác

*Thiết lập › Nhật ký thao tác* (quyền *Xem nhật ký thao tác*) ghi:

- **Thay đổi dữ liệu**: thêm, sửa (giá trị cũ → mới), xoá. Mật khẩu và số giấy tờ được che.
- **Đăng nhập, đăng nhập sai, khoá tài khoản** (sai mật khẩu 5 lần thì khoá 15 phút), **đăng xuất** trên web và app.
- **Xem file** (mỗi người mỗi file ghi một lần trong 10 phút) và **tải file**.
- **Xuất Excel** báo cáo.
- **Địa chỉ IP** của từng thao tác.

Lọc theo thao tác, loại dữ liệu, người thực hiện, mã đối tượng, IP, khoảng ngày. Bấm một dòng để xem chi tiết. Ở trang *Nhân viên*, biểu tượng đồng hồ trên dòng nhân viên mở nhật ký của người đó.

## Thiết lập chung

- *Thiết lập › Danh mục & công ty*:
  - thông tin công ty và tài khoản nhận tiền (để tạo mã VietQR);
  - phòng ban, chức vụ;
  - danh mục dùng chung (loại phí, loại chi phí, loại chứng từ…);
  - địa điểm và vùng giá;
  - tỷ giá.
- *Thiết lập › Giao diện* › **Đặt giao diện đang chọn làm mặc định** cho công ty.
- Trang Tổng quan › Tuỳ chỉnh › **Đặt làm mặc định công ty**.

## Trước khi chạy thật

1. Đặt `SEED_DEMO=false` và dùng database trống (không có dữ liệu mẫu).
2. Đổi mật khẩu `admin` ngay lần đăng nhập đầu.
3. Khai báo công ty, tài khoản ngân hàng, phòng ban, vai trò và phạm vi dữ liệu.
4. Gán **nhân viên phụ trách** cho từng khách hàng trước khi bật phạm vi *Chỉ của tôi* / *Phòng ban*.
