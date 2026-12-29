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
| `kinhdoanh` | Khách hàng, bảng giá, báo giá, đơn hàng | web, app |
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
| Báo cáo | Đúng hẹn, doanh thu và lãi gộp theo phương thức, khách hàng, xe |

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
