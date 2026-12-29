# Hướng dẫn cho Claude Code

- Dự án: Quản lý vận chuyển (logistics trong nước và quốc tế). .NET 11 modular monolith (Blazor Server + MudBlazor 9, Minimal API cho app), PostgreSQL 19, app Flutter trong `mobile/transport_app`.
- Ngôn ngữ giao diện và thông báo lỗi: tiếng Việt. Chủ dự án là PM, không chuyên code: giải thích thay đổi ngắn gọn bằng tiếng Việt.
- Build: `dotnet build TransportManager.slnx`; test: `dotnet test --project tests/TransportManager.Tests` (biến `TRANSPORT_TEST_DB` trỏ PostgreSQL).
- Ba loại tài khoản (`UserKind`): Staff đăng nhập web và app, Customer và Driver chỉ đăng nhập app. Service tự kiểm tra: khách chỉ thấy dữ liệu của `PartnerId`, tài xế chỉ thấy chuyến của `DriverId`.
- Tham chiếu phân hệ một chiều: Core ← Sales ← Fleet, Forwarding ← Finance. Chiều ngược lại đi qua `SharedKernel` (`IReceivableQuery`, `IDashboardContributor`, `IScheduledJob`, `INotificationService`).
- `Charge` (doanh thu, chi phí) nằm ở Sales, gắn với đơn, lô hoặc chuyến. Lãi lỗ phân bổ ở `ChargeService.PnlAsync`.
- Service tạo DbContext mỗi thao tác qua `IAppDbFactory`, không inject DbContext vào component Blazor.
- EF: lọc trước rồi mới `Select` sang record. `GroupBy` theo cột, không theo navigation.
- Đổi model thì tạo migration: `dotnet ef migrations add <Ten> -p src/TransportManager.Infrastructure -s src/TransportManager.Infrastructure -o Persistence/Migrations`. Không sửa migration đã chạy. Ràng buộc chống trùng lịch xe nằm ở `FleetModel.ExclusionSql`.
- Thời gian lưu UTC, hiển thị giờ Việt Nam (`Fmt`, `VnTime`; app: `vn`, `toUtcIso`).
- Không commit `.env`, thư mục `data/`. Không chạy `docker compose down -v`.
