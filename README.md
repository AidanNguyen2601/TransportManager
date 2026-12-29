# Quản lý vận chuyển

Hệ thống cho công ty logistics: đội xe riêng, thuê xe ngoài và giao nhận quốc tế. Web cho nhân viên, app cho tài xế, khách hàng và quản lý.

| Thành phần | Công nghệ |
|---|---|
| Web nhân viên + API | .NET 11, Blazor Server + MudBlazor 9, Minimal API (JWT) |
| Cơ sở dữ liệu | PostgreSQL 19, mỗi phân hệ một schema |
| App | Flutter (`mobile/transport_app`), một app cho 3 loại tài khoản, bản web chạy tại `/app` |
| Triển khai | Docker Compose: web `:8180`, PostgreSQL `:5462` |

## Chạy bằng Docker

```bash
cp .env.example .env        # đổi mật khẩu DB và JWT_KEY
docker compose up -d --build
```

- Web nhân viên: http://localhost:8180
- App: http://localhost:8180/app/ (điện thoại cùng mạng: `http://<IP máy chủ>:8180/app/`)
- Tra cứu công khai: http://localhost:8180/track

Lần build đầu tải bộ Flutter (hơn 1 GB) nên lâu; các lần sau dùng lại.

### Tài khoản dùng thử (mật khẩu `Demo@2026`, riêng `admin` dùng `ADMIN_PASSWORD`)

| Tài khoản | Vai trò | Đăng nhập ở |
|---|---|---|
| `admin` | Quản trị hệ thống | web, app |
| `giamdoc` | Xem và điều hành toàn bộ | web, app |
| `kinhdoanh` | Kinh doanh: khách hàng, bảng giá, báo giá, đơn hàng của khách mình phụ trách (KH001, KH002, KH004, KH005) | web, app |
| `kinhdoanh2` | Kinh doanh, chỉ thấy khách mình phụ trách (KH003): thử phân quyền theo phạm vi dữ liệu | web, app |
| `truongkd` | Trưởng phòng kinh doanh: thấy khách của cả phòng, được cấp thêm quyền xem và xuất báo cáo | web, app |
| `dieuphoi` | Ghép chuyến, giao xe, duyệt chi phí | web, app |
| `chungtu` | Lô quốc tế, container, chứng từ, hải quan | web, app |
| `ketoan` | Phí, bảng kê, thanh toán, báo cáo | web, app |
| `doixe` | Xe, tài xế, bảo dưỡng, nhiên liệu | web, app |
| `0903000001`, `0903000002` | Khách hàng | app |
| `0904000001`, `0904000002`, `0904000003` | Tài xế | app |

Tên công ty, người, biển số, số chứng từ và tài khoản ngân hàng trong dữ liệu mẫu đều là giả. Trước khi chạy thật: đặt `SEED_DEMO=false`, dùng database trống, khai báo công ty và tài khoản nhận tiền ở *Thiết lập › Công ty*.

## Phân hệ

| Phân hệ | Chức năng |
|---|---|
| Kinh doanh | Khách hàng, đối tác, hạn mức nợ; bảng giá bán và mua theo vùng, bậc số lượng, mức tối thiểu; báo giá nhiều loại tiền, khách đồng ý thành đơn |
| Đơn hàng | Trong nước (FTL, LTL), quốc tế (biển FCL/LCL, hàng không, bộ biên giới, phát nhanh); khối lượng tính cước tự tính; mốc hành trình; mã tra cứu công khai |
| Điều phối | Ghép nhiều đơn vào một chuyến, xe nhà hoặc thuê ngoài; chặn quá tải, giấy tờ hết hạn, trùng lịch xe và tài xế (chặn cả ở database) |
| Đội xe | Xe, tài xế, đăng kiểm, bảo hiểm, bằng lái, bảo dưỡng, nhiên liệu so với định mức; nhắc trước 30, 15, 7 ngày |
| Quốc tế | Lô gom nhiều đơn, vận đơn chủ và thứ cấp, container (kiểm tra ISO 6346), hạn lưu bãi và trả vỏ, bộ chứng từ theo phương thức, tờ khai và phân luồng |
| Tài chính | Doanh thu, chi phí theo đơn / lô / chuyến, tỷ giá, lãi lỗ từng đơn, bảng kê phải thu phải trả, VietQR, đối soát, tuổi nợ |
| Báo cáo | 18 báo cáo chuẩn (kinh doanh, vận hành, đội xe, quốc tế, tài chính), xuất Excel; báo cáo động viết bằng SQL trên các bộ dữ liệu `report.*` (chỉ đọc) |
| Quản trị | Phân quyền theo vai trò, theo người (cấp thêm / chặn quyền), theo tính năng và vùng dữ liệu (toàn công ty / phòng ban / của tôi); nhật ký thao tác (thay đổi dữ liệu, đăng nhập, đăng xuất, xem và tải file, xuất Excel, IP) |
| Giao diện | Menu trái / phải / trên / dưới, thu nhỏ, phím tắt; màu, font, cỡ chữ, sáng tối; lưới chọn 20/50/100 dòng, ẩn hiện, kéo thả, đổi độ rộng cột; trang tổng quan theo widget; tiếng Việt / English; hướng dẫn sử dụng tại `/help` |

### Khối lượng tính cước

| Phương thức | Cách tính |
|---|---|
| Hàng không | max(kg thực, m³ × 1.000.000 ÷ 6.000), làm tròn lên 0,5 kg |
| Phát nhanh | max(kg thực, m³ × 1.000.000 ÷ 5.000), làm tròn lên 0,5 kg |
| LTL, bộ biên giới | max(kg thực, m³ × 333) |
| Biển LCL | max(tấn, m³), tối thiểu 1 |
| Biển FCL / FTL | số container / một chuyến |

Hệ số nằm ở lớp `Chargeable` (`src/TransportManager.Modules.Sales/Domain.cs`). Hãng vận chuyển có thể dùng hệ số khác.

## Chưa có trong bản này

- Bài hướng dẫn và file Excel xuất ra chỉ có tiếng Việt (web và app có tiếng Anh). Từ điển dịch dùng chung web và app: `tools/i18n`.
- Báo cáo động cần tài khoản database có quyền tạo role (`CREATEROLE`) khi chạy migration để tạo role chỉ đọc `qlvc_report`. Tài khoản `POSTGRES_USER` của Docker Compose có sẵn quyền này.
- Chưa kết nối VNACCS, hoá đơn điện tử, thiết bị GPS, lịch tàu và tỷ giá ngân hàng: các số liệu này nhập tay.
- Chưa kiểm tra giới hạn giờ lái xe liên tục của tài xế.
- Vị trí xe lấy từ app khi tài xế mở màn hình chuyến. Trình duyệt chỉ cho lấy vị trí qua HTTPS (hoặc localhost), nên trên điện thoại dùng `http://<IP>` thì phần vị trí không hoạt động; bản Android không bị giới hạn này.

## File cài Android

```bash
docker build -f mobile/transport_app/Dockerfile.android --output dist .
```

## Kiểm thử

```bash
TRANSPORT_TEST_DB="Host=localhost;Port=5432;Username=postgres;Password=postgres" dotnet test --project tests/TransportManager.Tests
```
Test tích hợp tạo database riêng rồi xoá; không có PostgreSQL thì tự bỏ qua.

## Sao lưu

```bash
docker exec qlvc-postgres pg_dump -U qlvc transport_manager > sao-luu.sql
```
File đính kèm nằm ở volume `quanlyvanchuyen_qlvc-files`. Không chạy `docker compose down -v`: lệnh này xoá cả dữ liệu.
