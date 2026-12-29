# Kịch bản: hàng quốc tế

Hàng quốc tế đi theo **lô** (shipment). Một lô gom một hoặc nhiều đơn cùng phương thức và cùng chiều hàng, có vận đơn chủ, container, bộ chứng từ, tờ khai hải quan. Chặng xe tải đầu và cuối (lấy hàng ra cảng, kéo hàng từ cảng về) vẫn lập chuyến ở *Điều phối* như hàng nội địa.

## Kịch bản 4: Xuất khẩu đường biển nguyên container (FCL)

**Tình huống:** Công ty CP Điện tử Sao Mai (KH001) xuất 2 container 40HC từ Nhà máy Bình Dương đi cảng Los Angeles.

### Bước 1. Tạo đơn quốc tế (tài khoản `kinhdoanh`)

1. *Đơn hàng* › **Tạo đơn** › phương thức **Biển FCL**, chiều hàng **Xuất khẩu**.
2. Nơi đi là *Cảng / sân bay / cửa khẩu đi* (Cát Lái), nơi đến là cảng Los Angeles; điền địa chỉ lấy hàng tại nhà máy.
3. Nhập số container và loại container (40HC), tên hàng, mã HS, Incoterm.
4. **Lưu đơn** › **Xác nhận đơn**.

### Bước 2. Lập lô (tài khoản `chungtu`)

1. *Quốc tế › Lô hàng quốc tế*: khung **Đơn chờ lập lô** hiện các đơn quốc tế đã xác nhận.
2. Tích chọn các đơn cùng phương thức và chiều hàng › **Lập lô từ N đơn**.
3. Nhập hãng tàu, số booking, vận đơn chủ (MBL), tàu và chuyến, ETD, ETA, hạn hạ hàng (cut-off), hạn nộp chứng từ.
4. Hệ thống kiểm tra:
   - ETA phải sau ETD;
   - cut-off phải trước ETD;
   - số MAWB đúng số kiểm tra (hàng không).

### Bước 3. Container, chứng từ, hải quan

- **Thêm container**: số container được kiểm tra theo chuẩn ISO 6346. Nhập thêm số seal, VGM, số ngày miễn phí lưu bãi (DEM) và giữ vỏ (DET).
- **Thêm chứng từ**: hệ thống tạo sẵn bộ chứng từ theo phương thức (hoá đơn thương mại, phiếu đóng gói, vận đơn, C/O…). Với từng chứng từ:
  1. Tải file lên.
  2. Đánh dấu *đã nhận* / *đã duyệt*.
  3. Nếu cần, chia sẻ cho khách xem trên app. Lô gom hàng của nhiều khách thì không chia sẻ chung được: hãy đưa file vào đơn của từng khách.
- **Thêm tờ khai**:
  1. Nhập số tờ khai 12 số, mã loại hình, ngày khai.
  2. **Cập nhật** kết quả phân luồng: xanh, vàng hoặc đỏ.
  3. Bấm **Thông quan**.

### Bước 4. Chặng xe tải ra cảng (tài khoản `dieuphoi`)

Ở *Điều phối*, đơn quốc tế hiện chặng **Lấy → cảng / sân bay đi**. Lập chuyến đầu kéo như kịch bản nội địa; tài xế giao ở cảng (*Hạ tại cảng / sân bay*).

### Bước 5. Khởi hành, đến, đóng lô

1. **Ghi khởi hành** (ngày giờ tàu chạy thực tế). Lô đã khởi hành thì không gỡ đơn, không xoá container.
2. **Ghi đã đến** khi tàu cập cảng đích.
3. Tab **Chi phí lô**: ghi cước biển và phí của hãng tàu, đại lý. Chi phí chung của lô chia cho các đơn theo khối lượng tính cước.
4. **Đóng lô**: chỉ đóng được lô đã đến.

**Kết quả mong đợi:** khách thấy hành trình và chứng từ được chia sẻ trên app; báo cáo *Lô quốc tế theo hãng vận chuyển* có lô này.

## Kịch bản 5: Nhập khẩu hàng không / hàng lẻ (LCL)

Các bước giống kịch bản 4, khác ở chỗ:

- Phương thức **Hàng không**: khối lượng tính cước là số lớn hơn giữa kg thực và kg thể tích (m³ × 1.000.000 ÷ 6.000), làm tròn lên 0,5 kg. Vận đơn là **AWB** (3 số mã hãng + 8 số, có số kiểm tra).
- **Biển LCL**: tính cước theo số lớn hơn giữa tấn và m³ (tối thiểu 1).
- Chiều **Nhập khẩu**: chặng xe tải là **Cảng / sân bay đến → giao**, lập sau khi lô *Đã đến* và đã thông quan.
- Hạn **lưu bãi** và **trả vỏ** được nhắc trên trang Tổng quan (*Lô đến hạn hạ hàng trong 48 giờ*, *Lô sắp đến trong 48 giờ*).

## Nhắc việc tự động

Hệ thống tự gửi thông báo (chuông và app) cho nhân viên chứng từ khi:

- lô đã đặt chỗ sắp đến **hạn hạ hàng** (cut-off) hoặc **hạn nộp chứng từ**;
- container hàng nhập đã đến cảng sắp hết hoặc đã quá **hạn miễn phí lưu bãi (DEM)** hoặc **giữ vỏ (DET)**, trong vòng 2 ngày.

Trang Tổng quan còn có các ô: *Đơn quốc tế chờ lập lô*, *Lô đến hạn hạ hàng trong 48 giờ*, *Lô sắp đến trong 48 giờ*.
