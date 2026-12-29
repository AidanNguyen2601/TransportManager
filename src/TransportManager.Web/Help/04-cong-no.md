# Kịch bản: công nợ và thanh toán

Doanh thu và chi phí ghi theo từng **đơn**, **lô** hoặc **chuyến**. Các khoản được gom vào **bảng kê**:

- **Phải thu**: gửi khách.
- **Phải trả**: đối chiếu với nhà xe, hãng tàu, đại lý.

Số tiền trên màn hình là tiền Việt, chưa gồm VAT nếu không ghi khác.

## Kịch bản 6: Thu tiền khách qua VietQR

**Tình huống:** cuối tháng, kế toán lập bảng kê cho Công ty TNHH May mặc Phú An (KH002). Khách chuyển khoản qua mã VietQR.

### Bước 1. Lập bảng kê (tài khoản `ketoan`)

1. *Tài chính › Phải thu* › tab **Chưa lên bảng kê**: danh sách khách còn khoản chưa lập bảng kê (mặc định chỉ đơn đã giao; bật *Gồm cả đơn chưa giao* nếu cần).
2. Bấm vào khách KH002, tích các khoản cần thu, chọn **Ngày bảng kê** › **Lập bảng kê**.
3. Hạn thanh toán tự tính theo **Số ngày được nợ** của khách.

### Bước 2. Phát hành, gửi khách

1. Mở bảng kê › **Phát hành, gửi khách**. Nhập số hoá đơn điện tử nếu có.
2. Bảng kê có **mã VietQR** chứa sẵn số tiền và nội dung chuyển khoản. Khách thấy bảng kê và mã trên app.
3. Bấm **In** để in hoặc lưu PDF gửi khách.

### Bước 3. Khách báo đã chuyển (app khách `0903000002`)

Khách mở app › *Công nợ* › bảng kê › quét mã › **Tôi đã chuyển khoản** (nhập số tiền, nội dung). Khoản này ở trạng thái *Chờ xác nhận*.

### Bước 4. Đối soát, xác nhận (tài khoản `ketoan`)

1. *Tài chính › Thanh toán*: các khoản **Chờ xác nhận**.
2. Đối chiếu với sao kê ngân hàng, rồi bấm **Đã nhận tiền**, hoặc **Từ chối** kèm lý do gửi khách.
3. Bảng kê tự chuyển *Trả một phần* hoặc *Đã thanh toán*.

> Kế toán cũng có thể **Ghi thanh toán** trực tiếp trên bảng kê khi nhận tiền mặt hoặc bù trừ.
> Quyền **Xác nhận khoản khách báo đã chuyển** tách riêng với quyền ghi phí, để người lập bảng kê và người xác nhận tiền có thể là hai người khác nhau.

## Hạn mức nợ

- Mỗi khách có **Hạn mức nợ** (0 = không giới hạn) và **Số ngày được nợ** (*Khách hàng & đối tác* › sửa khách).
- Dư nợ được tính gồm hai phần:
  - bảng kê chưa thu;
  - doanh thu chưa lên bảng kê của các đơn đã xác nhận.
- Khi xác nhận đơn làm dư nợ vượt hạn mức, hệ thống cảnh báo. Chỉ người có quyền tài chính được xác nhận vượt hạn mức.

## Phải trả nhà cung cấp

1. *Tài chính › Phải trả* › **Chưa lên bảng kê**: chi phí của nhà xe, hãng tàu, đại lý (gồm cước thuê xe ngoài tự tạo khi lập chuyến).
2. Lập bảng kê như phải thu, rồi **Xác nhận phải trả**.
3. Ghi thanh toán khi chuyển tiền.

## Tuổi nợ, nhắc nợ

- *Tài chính › Tuổi nợ*: dư nợ theo số ngày quá hạn (chưa đến hạn, 1–30, 31–60, 61–90, trên 90 ngày).
- Hệ thống tự nhắc **khách hàng** (thông báo trên app) khi bảng kê sắp đến hạn hoặc đã quá hạn; trang Tổng quan của kế toán có ô *Bảng kê phải thu quá hạn*.
- Báo cáo *Tuổi nợ phải thu*, *Tiền đã thu, đã chi theo tháng* ở mục **Báo cáo**.
