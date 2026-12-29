using TransportManager.Modules.Core.Application;
using TransportManager.Modules.Core.Domain;
using TransportManager.Modules.Finance;
using TransportManager.Modules.Fleet;
using TransportManager.Modules.Forwarding;
using TransportManager.Modules.Sales;
using TransportManager.SharedKernel;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using P = TransportManager.SharedKernel.Permissions;

namespace TransportManager.Infrastructure.Persistence;

public sealed class SeedOptions
{
    public string AdminPassword { get; set; } = "Admin@2026";
    /// <summary>Tạo dữ liệu mẫu (khách, xe, đơn hàng, lô quốc tế, công nợ...). Tắt khi triển khai thật.</summary>
    public bool Demo { get; set; } = true;
    public string DemoPassword { get; set; } = "Demo@2026";
}

/// <summary>Áp migration và tạo dữ liệu khởi tạo. Chạy lại nhiều lần an toàn (chỉ tạo khi chưa có).</summary>
public sealed class DataSeeder(DbContextOptions<AppDbContext> options, IPasswordHasher hasher, IOptions<SeedOptions> seed, ILogger<DataSeeder> log, IFileStorage storage)
{
    public async Task RunAsync(CancellationToken ct = default)
    {
        await using var db = new AppDbContext(options);
        await db.Database.MigrateAsync(ct);
        if (await db.Set<AppRole>().AnyAsync(ct)) return;

        log.LogInformation("Khởi tạo dữ liệu ban đầu...");
        var roles = SeedRoles(db);
        var admin = new AppUser { UserName = "admin", FullName = "Quản trị hệ thống", Kind = UserKind.Staff, PasswordHash = hasher.Hash(seed.Value.AdminPassword), MustChangePassword = true };
        admin.Roles.Add(new UserRole { UserId = admin.Id, RoleId = roles["ADMIN"].Id });
        db.Add(admin);
        var cat = SeedCatalogs(db);
        var loc = SeedPorts(db);
        await db.SaveChangesAsync(ct);

        if (seed.Value.Demo) await new DemoData(db, hasher.Hash(seed.Value.DemoPassword), roles, cat, loc, storage).RunAsync(ct);
        log.LogInformation("Đã khởi tạo dữ liệu. Đăng nhập: admin / (Seed:AdminPassword)");
    }

    private static Dictionary<string, AppRole> SeedRoles(AppDbContext db)
    {
        AppRole R(string code, string name, string desc, params string[] perms) => new() { Code = code, Name = name, Description = desc, IsSystem = true, Permissions = [.. perms] };
        var list = new[]
        {
            R("ADMIN", "Quản trị hệ thống", "Toàn quyền", P.All.Select(x => x.Code).ToArray()),
            R("GIAMDOC", "Giám đốc", "Xem toàn bộ, điều hành", P.All.Select(x => x.Code).Where(c => !c.StartsWith("admin.") && c != P.ReportDesign).Append(P.Setup).ToArray()),
            R("KINHDOANH", "Kinh doanh", "Khách hàng, bảng giá, báo giá, đơn hàng của khách mình phụ trách", P.PartnerManage, P.SalesView, P.SalesManage, P.OrderView, P.OrderManage, P.DispatchView, P.ForwardingView),
            R("DIEUPHOI", "Điều phối", "Ghép chuyến, giao xe, theo dõi chuyến", P.OrderView, P.OrderManage, P.DispatchView, P.DispatchManage, P.ForwardingView),
            R("CHUNGTU", "Chứng từ quốc tế", "Lô hàng, container, chứng từ, hải quan", P.OrderView, P.OrderManage, P.ForwardingView, P.ForwardingManage, P.DispatchView),
            R("KETOAN", "Kế toán", "Doanh thu, chi phí, bảng kê, thanh toán, báo cáo", P.OrderView, P.SalesView, P.DispatchView, P.ForwardingView, P.FinanceView, P.FinanceManage, P.ReportView),
            R("DOIXE", "Quản lý đội xe", "Xe, tài xế, bảo dưỡng, nhiên liệu", P.DispatchView, P.FleetManage),
        };
        list.Single(r => r.Code == "KINHDOANH").DataScope = DataScope.Own; // nhân viên kinh doanh chỉ thấy khách mình phụ trách
        // quyền tách nhỏ (huỷ đơn, duyệt chi phí, xác nhận tiền, xuất Excel...): vai trò có quyền gốc thì có luôn quyền tách
        foreach (var r in list)
            foreach (var (from, to) in P.SplitFrom)
                if (r.Permissions.Contains(from) && !r.Permissions.Contains(to)) r.Permissions.Add(to);
        db.AddRange(list);
        return list.ToDictionary(r => r.Code);
    }

    private static Dictionary<string, CatalogItem> SeedCatalogs(AppDbContext db)
    {
        var d = new Dictionary<string, CatalogItem>();
        void Add(CatalogCategory c, params (string Code, string Name)[] items)
        {
            var i = 0;
            foreach (var (code, name) in items) { var x = new CatalogItem { Category = c, Code = code, Name = name, SortOrder = ++i }; db.Add(x); d[$"{c}:{code}"] = x; }
        }
        Add(CatalogCategory.ChargeCode, ("CUOC", "Cước vận chuyển"), ("THC", "Phí xếp dỡ tại cảng (THC)"), ("DO", "Phí lệnh giao hàng (D/O)"), ("CFS", "Phí khai thác hàng lẻ (CFS)"), ("BL", "Phí chứng từ (B/L, AWB)"),
            ("HQ", "Dịch vụ hải quan"), ("BOC", "Bốc xếp"), ("NL", "Phụ phí nhiên liệu"), ("LUU", "Lưu ca, lưu bãi"), ("CHIHO", "Chi hộ"), ("KHAC", "Phí khác"));
        Add(CatalogCategory.ExpenseType, ("CD", "Phí cầu đường"), ("BB", "Bến bãi, gửi xe"), ("BX", "Bốc xếp"), ("AN", "Ăn ở"), ("SC", "Sửa chữa dọc đường"), ("KHAC", "Khác"));
        Add(CatalogCategory.DocumentType, ("INV", "Hoá đơn thương mại"), ("PL", "Phiếu đóng gói"), ("BL", "Vận đơn"), ("CO", "Chứng nhận xuất xứ"), ("TK", "Tờ khai hải quan"), ("BBGN", "Biên bản giao nhận"));
        Add(CatalogCategory.CargoType, ("THUONG", "Hàng thường"), ("DT", "Điện tử"), ("MM", "Dệt may"), ("TP", "Thực phẩm khô"), ("LANH", "Hàng lạnh"), ("DVN", "Hàng dễ vỡ"), ("NH", "Hàng nguy hiểm"));
        Add(CatalogCategory.PackageType, ("CTN", "Thùng carton"), ("PLT", "Pallet"), ("BAO", "Bao"), ("CASE", "Kiện gỗ"), ("CUON", "Cuộn"));
        return d;
    }

    /// <summary>Cảng, sân bay, cửa khẩu thường dùng (mã UN/LOCODE hoặc IATA).</summary>
    private static Dictionary<string, Location> SeedPorts(AppDbContext db)
    {
        var d = new Dictionary<string, Location>();
        void Add(string code, string name, LocationKind kind, string country, string zone, string? addr = null, double? lat = null, double? lng = null)
        { var x = new Location { Code = code, Name = name, Kind = kind, CountryCode = country, Zone = zone, Address = addr, Lat = lat, Lng = lng }; db.Add(x); d[code] = x; }
        Add("VNCLI", "Cảng Cát Lái", LocationKind.SeaPort, "VN", "HCM", "Cát Lái, TP.HCM", 10.757, 106.789);
        Add("VNHPH", "Cảng Hải Phòng", LocationKind.SeaPort, "VN", "HPH", "Hải An, Hải Phòng", 20.846, 106.730);
        Add("VNDAD", "Cảng Tiên Sa, Đà Nẵng", LocationKind.SeaPort, "VN", "DAD", "Sơn Trà, Đà Nẵng", 16.121, 108.215);
        Add("SGN", "Sân bay Tân Sơn Nhất", LocationKind.Airport, "VN", "HCM", "Tân Bình, TP.HCM", 10.818, 106.652);
        Add("HAN", "Sân bay Nội Bài", LocationKind.Airport, "VN", "HAN", "Sóc Sơn, Hà Nội", 21.221, 105.807);
        Add("HUUNGHI", "Cửa khẩu Hữu Nghị", LocationKind.BorderGate, "VN", "LSN", "Đồng Đăng, Lạng Sơn", 21.977, 106.712);
        Add("MOCBAI", "Cửa khẩu Mộc Bài", LocationKind.BorderGate, "VN", "TNN", "Bến Cầu, Tây Ninh", 11.075, 106.180);
        Add("CNSHA", "Cảng Thượng Hải", LocationKind.SeaPort, "CN", "SHA"); Add("CNSZX", "Cảng Thâm Quyến", LocationKind.SeaPort, "CN", "SZX"); Add("KRPUS", "Cảng Busan", LocationKind.SeaPort, "KR", "PUS");
        Add("SGSIN", "Cảng Singapore", LocationKind.SeaPort, "SG", "SIN"); Add("USLAX", "Cảng Los Angeles", LocationKind.SeaPort, "US", "LAX"); Add("DEHAM", "Cảng Hamburg", LocationKind.SeaPort, "DE", "HAM");
        Add("NRT", "Sân bay Narita", LocationKind.Airport, "JP", "NRT"); Add("ICN", "Sân bay Incheon", LocationKind.Airport, "KR", "ICN"); Add("FRA", "Sân bay Frankfurt", LocationKind.Airport, "DE", "FRA");
        Add("CNPIN", "Bằng Tường, Quảng Tây", LocationKind.BorderGate, "CN", "PIN"); Add("KHPNH", "Kho Phnom Penh", LocationKind.Warehouse, "KH", "PNH");
        return d;
    }
}

/// <summary>Dữ liệu mẫu: mọi tên công ty, người, biển số, số chứng từ đều là giả.</summary>
internal sealed class DemoData(AppDbContext db, string pwd, Dictionary<string, AppRole> roles, Dictionary<string, CatalogItem> cat, Dictionary<string, Location> loc, IFileStorage storage)
{
    private readonly Random _r = new(2026);
    private readonly DateTime _now = DateTime.UtcNow;
    private readonly DateOnly _today = DateOnly.FromDateTime(DateTime.UtcNow.AddHours(7));
    private readonly Dictionary<string, int> _seq = [];
    private readonly Dictionary<string, Partner> _p = [];
    private readonly Dictionary<string, AppUser> _u = [];
    private readonly List<Vehicle> _v = [];
    private readonly List<Driver> _d = [];
    private readonly List<Charge> _charges = [];
    private readonly List<TransportOrder> _orders = [];
    private readonly Dictionary<Guid, int> _odo = [];

    private Guid Fee(string c) => cat[$"{CatalogCategory.ChargeCode}:{c}"].Id;
    private Guid Exp(string c) => cat[$"{CatalogCategory.ExpenseType}:{c}"].Id;
    private string Code(string prefix, DateTime at) { var k = $"{prefix}-{at.AddHours(7):yyMM}"; _seq[k] = _seq.GetValueOrDefault(k) + 1; return $"{k}-{_seq[k]:0000}"; }
    private string Rnd(int n) { const string c = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789"; return new string(Enumerable.Range(0, n).Select(_ => c[_r.Next(c.Length)]).ToArray()); }
    private string Container() { var b = new[] { "SBDU", "VLSU", "TRDU" }[_r.Next(3)] + _r.Next(100000, 999999); return Enumerable.Range(0, 10).Select(i => b + i).First(ShippingNumbers.IsContainer); }
    private string Awb() { var n = _r.Next(1000000, 9999999); return $"999-{n}{n % 7}"; }
    private static DateTime At(DateOnly d, int h, int m = 0) => VnTime.ToUtc(d, new TimeOnly(h, m));

    public async Task RunAsync(CancellationToken ct)
    {
        Users(); Partners(); Places(); Fleet(); Rates();
        await db.SaveChangesAsync(ct);
        History(); International(); Running(); Quotes();
        await db.SaveChangesAsync(ct);
        Statements();
        db.AddRange(_seq.Select(x => new NumberSequence { Key = x.Key, Value = x.Value }));
        await db.SaveChangesAsync(ct);
        await FilesAsync(ct);
        CustomReports();
        await db.SaveChangesAsync(ct);
    }

    private void Users()
    {
        var dep = new Dictionary<string, Department>();
        foreach (var (c, n) in new[] { ("BGD", "Ban giám đốc"), ("KD", "Kinh doanh"), ("DP", "Điều phối vận tải"), ("CT", "Chứng từ - Giao nhận quốc tế"), ("KT", "Kế toán"), ("DX", "Đội xe") }) { dep[c] = new Department { Code = c, Name = n }; db.Add(dep[c]); }
        void U(string name, string full, string role, string d) { var u = new AppUser { UserName = name, FullName = full, Kind = UserKind.Staff, PasswordHash = pwd, DepartmentId = dep[d].Id, Email = $"{name}@example.vn", EmployeeCode = $"NV{_u.Count + 1:000}" }; u.Roles.Add(new UserRole { UserId = u.Id, RoleId = roles[role].Id }); db.Add(u); _u[name] = u; }
        U("giamdoc", "Trần Quốc Thịnh", "GIAMDOC", "BGD"); U("kinhdoanh", "Lê Thị Mai Anh", "KINHDOANH", "KD");
        // ví dụ phạm vi dữ liệu: nhân viên kinh doanh thứ hai (chỉ khách mình phụ trách) và trưởng phòng (cả phòng kinh doanh, được cấp thêm quyền báo cáo)
        U("kinhdoanh2", "Phan Ngọc Bích", "KINHDOANH", "KD");
        U("truongkd", "Đinh Gia Huy", "KINHDOANH", "KD"); _u["truongkd"].DataScope = DataScope.Department; _u["truongkd"].GrantedPermissions = [Permissions.ReportView, Permissions.ReportExport]; U("dieuphoi", "Phạm Văn Đức", "DIEUPHOI", "DP"); U("chungtu", "Nguyễn Thu Hà", "CHUNGTU", "CT"); U("ketoan", "Võ Ngọc Lan", "KETOAN", "KT"); U("doixe", "Hồ Minh Tâm", "DOIXE", "DX");
        db.Add(new SystemSetting { Key = "company", Value = System.Text.Json.JsonSerializer.Serialize(new CompanyProfile { Name = "Công ty CP Logistics Mẫu", TaxCode = "0300000001", Address = "Số 1 đường Mẫu, TP.HCM", Hotline = "1900 0000", Email = "lienhe@example.vn", BankBin = "970436", BankName = "Vietcombank", BankAccountNo = "0000000000", BankAccountName = "CONG TY CP LOGISTICS MAU" }) });
    }

    private void Partners()
    {
        void C(string code, string name, string contact, string phone, decimal limit, int days, string tax) { var x = new Partner { Code = code, Name = name, IsCustomer = true, ContactName = contact, Phone = phone, Email = $"{code.ToLowerInvariant()}@example.vn", CreditLimit = limit, PaymentTermDays = days, TaxCode = tax, SalesUserId = _u["kinhdoanh"].Id, Address = "Địa chỉ mẫu" }; db.Add(x); _p[code] = x; }
        void S(string code, string name, CarrierKind k, int days = 30, string country = "VN") { var x = new Partner { Code = code, Name = name, Carrier = k, PaymentTermDays = days, CountryCode = country, Phone = $"028 {_r.Next(1000, 9999)} {_r.Next(1000, 9999)}" }; db.Add(x); _p[code] = x; }
        C("KH001", "Công ty CP Điện tử Sao Mai", "Đặng Hải Yến", "0903000001", 800_000_000, 30, "0301000011"); C("KH002", "Công ty TNHH May mặc Phú An", "Bùi Thanh Tùng", "0903000002", 500_000_000, 15, "0301000022");
        C("KH003", "Công ty Thực phẩm Đồng Xanh", "Ngô Thị Hạnh", "0903000003", 300_000_000, 15, "0301000033"); _p["KH003"].SalesUserId = _u["kinhdoanh2"].Id; C("KH004", "Công ty TNHH Nội thất Gỗ Việt", "Trịnh Văn Long", "0903000004", 0, 30, "0301000044"); C("KH005", "Công ty Thiết bị y tế An Khang", "Mai Phương Thảo", "0903000005", 200_000_000, 7, "0301000055");
        S("NX01", "Nhà xe Hoàng Phát", CarrierKind.Trucking, 15); S("NX02", "Vận tải Trường Lộc", CarrierKind.Trucking); S("HT01", "Hãng tàu Biển Đông", CarrierKind.ShippingLine); S("HT02", "Hãng tàu Thái Bình Xanh", CarrierKind.ShippingLine); S("HB01", "Hãng bay Cánh Én", CarrierKind.Airline);
        S("CP01", "Chuyển phát Toàn Cầu", CarrierKind.Express); S("DL01", "Shanghai Sample Forwarding", CarrierKind.Agent, 30, "CN"); S("DL02", "Pacific Sample Logistics", CarrierKind.Agent, 30, "US"); S("HQ01", "Đại lý hải quan Minh Khôi", CarrierKind.CustomsBroker, 15);
        foreach (var c in new[] { "KH001", "KH002" }) db.Add(new AppUser { UserName = _p[c].Phone!, FullName = _p[c].ContactName!, Phone = _p[c].Phone, Email = _p[c].Email, Kind = UserKind.Customer, PartnerId = _p[c].Id, PasswordHash = pwd });
    }

    private void Places()
    {
        void Add(string code, string name, string zone, string addr, string contact, string phone, double lat, double lng, LocationKind k = LocationKind.Warehouse) { var x = new Location { Code = code, Name = name, Kind = k, Zone = zone, Address = addr, ContactName = contact, Phone = phone, Lat = lat, Lng = lng }; db.Add(x); loc[code] = x; }
        Add("KHO-TD", "Kho Thủ Đức", "HCM", "Khu công nghệ cao, TP.HCM", "Anh Khoa", "0905000101", 10.855, 106.790); Add("NM-BD", "Nhà máy Bình Dương", "BDG", "KCN VSIP, Bình Dương", "Chị Nga", "0905000102", 10.933, 106.711); Add("KHO-DN", "Kho Đà Nẵng", "DAD", "KCN Hoà Khánh, Đà Nẵng", "Anh Phúc", "0905000103", 16.082, 108.150);
        Add("KHO-HN", "Kho Long Biên", "HAN", "Long Biên, Hà Nội", "Chị Hương", "0905000104", 21.040, 105.900); Add("NM-BN", "Nhà máy Bắc Ninh", "BNH", "KCN Yên Phong, Bắc Ninh", "Anh Sơn", "0905000105", 21.200, 105.990); Add("KHO-CT", "Kho Cần Thơ", "VCA", "KCN Trà Nóc, Cần Thơ", "Anh Hậu", "0905000106", 10.090, 105.720);
        Add("ST-NT", "Trung tâm phân phối Nha Trang", "NHA", "Diên Khánh, Khánh Hoà", "Chị Trâm", "0905000107", 12.260, 109.110);
    }

    private void Fleet()
    {
        void V(string plate, string type, string brand, int year, decimal kg, decimal cbm, decimal norm, int odo, int insp, int ins, bool reefer = false) { var v = new Vehicle { Plate = plate, Type = type, Brand = brand, Year = year, PayloadKg = kg, VolumeCbm = cbm, FuelNorm = norm, OdometerKm = odo, InspectionExpiry = _today.AddDays(insp), InsuranceExpiry = _today.AddDays(ins), BadgeExpiry = _today.AddDays(insp + 200), IsReefer = reefer }; db.Add(v); _v.Add(v); _odo[v.Id] = odo; }
        V("51C-111.11", "Xe tải 2,5T", "Isuzu", 2022, 2500, 16, 11, 82000, 150, 200); V("51C-222.22", "Xe tải 5T", "Hino", 2021, 5000, 30, 15, 121000, 95, 60); V("51C-333.33", "Xe tải 8T", "Hino", 2020, 8000, 42, 19, 168000, 22, 120);
        V("51C-444.44", "Xe tải 15T", "Hyundai", 2023, 15000, 55, 26, 64000, 240, 300); V("51C-555.55", "Xe lạnh 5T", "Isuzu", 2022, 5000, 26, 17, 73000, 180, 12, true); V("51D-666.66", "Đầu kéo 40ft", "Howo", 2021, 28000, 76, 34, 205000, 130, 90); V("51D-777.77", "Đầu kéo 40ft", "Hyundai", 2022, 28000, 76, 33, 154000, 210, 260);
        var names = new[] { "Nguyễn Văn Hùng", "Trần Minh Quân", "Lê Hoàng Nam", "Phan Thanh Bình", "Đỗ Quốc Việt", "Huỳnh Tấn Phát", "Vũ Đình Khải" };
        for (var i = 0; i < names.Length; i++)
        {
            var d = new Driver { Code = $"TX{i + 1:000}", FullName = names[i], Phone = $"090400000{i + 1}", LicenseNo = $"79{_r.Next(1000000, 9999999)}{i}", LicenseClass = i < 2 ? "C" : i < 5 ? "D" : "CE", LicenseExpiry = _today.AddDays(i == 3 ? 25 : 400 + i * 30), HealthCheckExpiry = _today.AddDays(i == 1 ? -5 : 120 + i * 20), DefaultVehicleId = _v[i].Id };
            db.Add(d); _d.Add(d);
            if (i < 3) db.Add(new AppUser { UserName = d.Phone, FullName = d.FullName, Phone = d.Phone, Kind = UserKind.Driver, DriverId = d.Id, PasswordHash = pwd });
        }
        foreach (var (i, days, txt, cost, next) in new[] { (0, -40, "Thay dầu, lọc dầu", 2_800_000m, 50), (2, -75, "Thay lốp trước", 11_500_000m, 15), (5, -20, "Bảo dưỡng cấp 2", 9_200_000m, 70), (3, -8, "Kiểm tra phanh", 1_600_000m, 82) })
            db.Add(new Maintenance { VehicleId = _v[i].Id, Date = _today.AddDays(days), Content = txt, Garage = "Gara Mẫu", Cost = cost, OdometerKm = _v[i].OdometerKm - 1500, NextDate = _today.AddDays(next) });
    }

    private void Rates()
    {
        foreach (var (c, r) in new[] { ("USD", 26_300m), ("CNY", 3_650m), ("EUR", 30_500m), ("JPY", 172m) }) db.Add(new ExchangeRate { Currency = c, Rate = r, Date = _today.AddMonths(-6) });
        void R(RateSide side, TransportMode m, string a, string b, string? eq, RateBasis basis, decimal price, decimal min = 0, decimal from = 0, string cur = "VND", string fee = "CUOC", string? partner = null) =>
            db.Add(new RateCard { Side = side, Mode = m, OriginZone = a, DestinationZone = b, EquipmentType = eq, Basis = basis, Price = price, MinCharge = min, FromQty = from, Currency = cur, ChargeCodeId = Fee(fee), PartnerId = partner is null ? null : _p[partner].Id, ValidFrom = _today.AddMonths(-6), ValidTo = _today.AddMonths(6) });
        foreach (var (a, b, p5, p15, kg) in new[] { ("HCM", "HAN", 19_500_000m, 34_000_000m, 3_600m), ("HCM", "DAD", 12_000_000m, 21_000_000m, 2_400m), ("BDG", "HAN", 19_800_000m, 34_500_000m, 3_700m), ("HCM", "VCA", 4_200_000m, 7_800_000m, 1_300m), ("HCM", "NHA", 7_500_000m, 13_000_000m, 1_800m), ("HAN", "HCM", 17_000_000m, 30_000_000m, 3_300m) })
        {
            R(RateSide.Sell, TransportMode.Ftl, a, b, "Xe tải 5T", RateBasis.PerTrip, p5); R(RateSide.Sell, TransportMode.Ftl, a, b, "Xe tải 15T", RateBasis.PerTrip, p15);
            R(RateSide.Sell, TransportMode.Ltl, a, b, null, RateBasis.PerKg, kg, 350_000); R(RateSide.Sell, TransportMode.Ltl, a, b, null, RateBasis.PerKg, kg * 0.85m, 350_000, 1000);
            R(RateSide.Buy, TransportMode.Ftl, a, b, "Xe tải 15T", RateBasis.PerTrip, p15 * 0.82m, partner: "NX01");
        }
        R(RateSide.Sell, TransportMode.SeaFcl, "HCM", "LAX", "40HC", RateBasis.PerContainer, 2_450, cur: "USD"); R(RateSide.Sell, TransportMode.SeaFcl, "HCM", "HAM", "40HC", RateBasis.PerContainer, 2_900, cur: "USD"); R(RateSide.Sell, TransportMode.SeaFcl, "SHA", "HCM", "40HC", RateBasis.PerContainer, 620, cur: "USD");
        R(RateSide.Sell, TransportMode.SeaFcl, "HCM", "LAX", "40HC", RateBasis.PerContainer, 190, cur: "USD", fee: "THC"); R(RateSide.Sell, TransportMode.SeaFcl, "SHA", "HCM", "40HC", RateBasis.PerContainer, 190, cur: "USD", fee: "THC"); R(RateSide.Sell, TransportMode.SeaLcl, "SHA", "HCM", null, RateBasis.PerRevenueTon, 28, 40, cur: "USD"); R(RateSide.Sell, TransportMode.SeaLcl, "SHA", "HCM", null, RateBasis.PerRevenueTon, 18, 18, cur: "USD", fee: "CFS");
        R(RateSide.Sell, TransportMode.Air, "HCM", "NRT", null, RateBasis.PerKg, 3.4m, 90, cur: "USD"); R(RateSide.Sell, TransportMode.Air, "HCM", "NRT", null, RateBasis.PerKg, 2.9m, 90, 100, "USD"); R(RateSide.Sell, TransportMode.Air, "HCM", "FRA", null, RateBasis.PerKg, 4.8m, 120, cur: "USD");
        R(RateSide.Sell, TransportMode.Express, "HCM", "NRT", null, RateBasis.PerKg, 11, 35, cur: "USD"); R(RateSide.Sell, TransportMode.CrossBorder, "HAN", "PIN", null, RateBasis.PerKg, 2_200, 1_500_000); R(RateSide.Sell, TransportMode.CrossBorder, "HCM", "PNH", null, RateBasis.PerKg, 3_100, 1_500_000);
        R(RateSide.Buy, TransportMode.SeaFcl, "HCM", "LAX", "40HC", RateBasis.PerContainer, 2_100, cur: "USD", partner: "HT01"); R(RateSide.Buy, TransportMode.Air, "HCM", "NRT", null, RateBasis.PerKg, 2.4m, cur: "USD", partner: "HB01");
    }

    private TransportOrder Order(string cust, TransportMode mode, TradeDirection dir, string from, string to, string cargo, int pk, decimal kg, decimal cbm, DateTime created, DateTime pickup, DateTime due, OrderStatus st, int cont = 0, string? pickupAddr = null, string? deliverAddr = null)
    {
        Location a = loc[from], b = loc[to];
        var o = new TransportOrder
        {
            Code = Code("DH", created), TrackingCode = "VC" + Rnd(10), CustomerId = _p[cust].Id, Mode = mode, Direction = dir, Status = st, OriginId = a.Id, DestinationId = b.Id, PickupAddress = pickupAddr ?? a.Address ?? a.Name, PickupContact = a.ContactName, PickupPhone = a.Phone,
            DeliveryAddress = deliverAddr ?? b.Address ?? b.Name, ConsigneeName = b.ContactName ?? "Người nhận mẫu", ConsigneePhone = b.Phone, PickupAt = pickup, DeliveryDue = due, CargoDescription = cargo, Packages = pk, GrossKg = kg, Cbm = cbm, Containers = cont, ContainerType = cont > 0 ? "40HC" : null,
            ChargeableQty = Chargeable.Of(mode, kg, cbm, cont), Incoterm = dir == TradeDirection.Domestic ? null : dir == TradeDirection.Export ? "CIF" : "FOB", SalesUserId = _p[cust].SalesUserId, CreatedAt = created, CustomerRef = _r.Next(2) == 0 ? $"PO-{_r.Next(1000, 9999)}" : null, CargoValue = kg * 150_000
        };
        db.Add(o); _orders.Add(o);
        Ms(o, MilestoneCode.Created, created);
        if (st >= OrderStatus.Confirmed) Ms(o, MilestoneCode.Confirmed, created.AddHours(2));
        return o;
    }
    private void Ms(TransportOrder o, MilestoneCode c, DateTime at, string? place = null, string? note = null) { if (at <= _now) db.Add(new OrderMilestone { OrderId = o.Id, Code = c, At = at, Place = place, Note = note, CreatedAt = at }); }
    private Charge Chg(ChargeSide s, string partner, string fee, string desc, DateTime at, decimal qty, decimal price, string cur = "VND", decimal vat = 8, TransportOrder? o = null, Shipment? sh = null, Trip? t = null)
    {
        var c = new Charge { Side = s, PartnerId = _p[partner].Id, ChargeCodeId = Fee(fee), Description = desc, Date = VnTime.DateOf(at), Quantity = qty, UnitPrice = price, Currency = cur, ExchangeRate = cur == "USD" ? 26_300 : cur == "CNY" ? 3_650 : 1, VatRate = vat, OrderId = o?.Id, ShipmentId = sh?.Id, TripId = t?.Id, CreatedAt = at };
        c.Recalculate(); db.Add(c); _charges.Add(c); return c;
    }

    private Trip NewTrip(int? v, string? carrier, DateTime start, DateTime end, TripStatus st, decimal hire = 0)
    {
        var t = new Trip { Code = Code("CX", start), VehicleId = v is { } i ? _v[i].Id : null, DriverId = v is { } j ? _d[j].Id : null, CarrierId = carrier is null ? null : _p[carrier].Id, ExternalPlate = carrier is null ? null : $"60C-{_r.Next(100, 999)}.{_r.Next(10, 99)}", ExternalDriver = carrier is null ? null : "Tài xế nhà xe", ExternalPhone = carrier is null ? null : "0906000000", HireCost = hire, PlannedStart = start, PlannedEnd = end, Status = st, CreatedAt = start.AddHours(-20) };
        db.Add(t); return t;
    }
    private void Stops(Trip t, List<(TransportOrder O, TripLeg Leg)> orders, int done, DateTime start, DateTime end)
    {
        var all = orders.Select(x => (x.O, x.Leg, K: StopKind.Pickup)).Concat(orders.Select(x => (x.O, x.Leg, K: StopKind.Delivery))).ToList();
        for (var i = 0; i < all.Count; i++)
        {
            var (o, leg, k) = all[i];
            var port = leg == TripLeg.LastMile && k == StopKind.Pickup ? loc.Values.First(l => l.Id == o.DestinationId) : leg == TripLeg.FirstMile && k == StopKind.Delivery ? loc.Values.First(l => l.Id == o.OriginId) : null;
            var at = k == StopKind.Pickup ? start.AddMinutes(40 + 45 * i) : end.AddMinutes(-40 * (all.Count - 1 - i));
            var s = new TripStop { TripId = t.Id, Seq = i + 1, OrderId = o.Id, Kind = k, IsFinal = leg != TripLeg.FirstMile, Place = port?.Name ?? (k == StopKind.Pickup ? o.PickupAddress : o.DeliveryAddress), Contact = k == StopKind.Pickup ? o.PickupContact : o.ConsigneeName, Phone = k == StopKind.Pickup ? o.PickupPhone : o.ConsigneePhone };
            if (i < done)
            {
                s.Status = StopStatus.Done; s.ArrivedAt = at.AddMinutes(-20); s.DoneAt = at; if (k == StopKind.Delivery) s.ReceiverName = o.ConsigneeName;
                Ms(o, k == StopKind.Pickup ? (leg == TripLeg.LastMile ? MilestoneCode.OutForDelivery : MilestoneCode.PickedUp) : s.IsFinal ? MilestoneCode.Delivered : MilestoneCode.AtWarehouse, at, s.Place, k == StopKind.Delivery && s.IsFinal ? $"Người nhận: {s.ReceiverName}" : null);
                if (k == StopKind.Delivery && s.IsFinal) o.DeliveredAt = at;
            }
            db.Add(s);
        }
    }

    /// <summary>Đơn trong nước đã giao, trải đều 5 tháng.</summary>
    private void History()
    {
        var lanes = new[] { ("KHO-TD", "KHO-HN", 52, 1750, 19_500_000m, 34_000_000m, 3_600m), ("KHO-TD", "KHO-DN", 26, 950, 12_000_000m, 21_000_000m, 2_400m), ("NM-BD", "KHO-HN", 54, 1760, 19_800_000m, 34_500_000m, 3_700m), ("KHO-TD", "KHO-CT", 7, 175, 4_200_000m, 7_800_000m, 1_300m), ("KHO-TD", "ST-NT", 12, 430, 7_500_000m, 13_000_000m, 1_800m) };
        var goods = new[] { "Linh kiện điện tử", "Quần áo thành phẩm", "Thực phẩm đóng gói", "Bàn ghế gỗ", "Thiết bị y tế", "Vải cuộn" };
        var custs = new[] { "KH001", "KH002", "KH003", "KH004", "KH005" };
        for (var day = -145; day <= -4; day += 3)
        {
            var start = At(_today.AddDays(day), 6 + _r.Next(3)); var lane = lanes[_r.Next(lanes.Length)]; var end = start.AddHours(lane.Item3);
            if (end > _now.AddHours(-12)) continue;
            if (_r.Next(5) < 2)
            {   // chuyến ghép 2–3 đơn, xe nhà
                var v = 1 + _r.Next(3); var list = new List<(TransportOrder, TripLeg)>();
                for (var i = 0; i < 2 + _r.Next(2); i++)
                {
                    var c = _r.Next(custs.Length); decimal kg = 400 + _r.Next(10) * 80; var cbm = Math.Round(kg / 260, 2);
                    var o = Order(custs[c], TransportMode.Ltl, TradeDirection.Domestic, lane.Item1, lane.Item2, goods[c], 8 + _r.Next(30), kg, cbm, start.AddDays(-2), start, end.AddHours(_r.Next(9) == 0 ? -3 : 8), OrderStatus.Completed);
                    Chg(ChargeSide.Revenue, custs[c], "CUOC", "Cước hàng ghép", end, o.ChargeableQty, lane.Item7, o: o); list.Add((o, TripLeg.Full));
                }
                Own(v, list, start, end, lane.Item4);
            }
            else
            {
                var c = _r.Next(custs.Length); var big = _r.Next(2) == 0; decimal kg = big ? 9000 + _r.Next(5) * 900 : 2600 + _r.Next(5) * 400;
                var o = Order(custs[c], TransportMode.Ftl, TradeDirection.Domestic, lane.Item1, lane.Item2, goods[c], 60 + _r.Next(200), kg, Math.Round(kg / 300, 2), start.AddDays(-2), start, end.AddHours(_r.Next(8) == 0 ? -4 : 10), OrderStatus.Completed);
                Chg(ChargeSide.Revenue, custs[c], "CUOC", $"Cước nguyên chuyến {(big ? "15T" : "5T")}", end, 1, big ? lane.Item6 : lane.Item5, o: o);
                if (_r.Next(4) == 0) Chg(ChargeSide.Revenue, custs[c], "BOC", "Bốc xếp hai đầu", end, 1, 900_000, o: o);
                if (big && _r.Next(2) == 0)
                {
                    var hire = Math.Round(lane.Item6 * 0.8m, 0); var nx = _r.Next(2) == 0 ? "NX01" : "NX02";
                    var t = NewTrip(null, nx, start, end, TripStatus.Completed, hire); t.StartedAt = start; t.CompletedAt = end; Stops(t, [(o, TripLeg.Full)], 2, start, end);
                    Chg(ChargeSide.Cost, nx, "CUOC", $"Cước thuê xe chuyến {t.Code}", start, 1, hire, t: t);
                }
                else Own(big ? 3 : 1, [(o, TripLeg.Full)], start, end, lane.Item4);
            }
        }
    }

    private void Own(int v, List<(TransportOrder, TripLeg)> list, DateTime start, DateTime end, int km)
    {
        var t = NewTrip(v, null, start, end, TripStatus.Completed); t.StartedAt = start; t.CompletedAt = end; var id = _v[v].Id;
        t.StartOdometer = _odo[id]; _odo[id] += km + _r.Next(30); t.EndOdometer = _odo[id]; _v[v].OdometerKm = _odo[id];
        Stops(t, list, list.Count * 2, start, end);
        db.Add(new DriverExpense { TripId = t.Id, DriverId = t.DriverId, TypeId = Exp("CD"), Amount = Math.Round(km * 1_350m / 1000) * 1000, At = end, Status = ExpenseStatus.Approved, DecidedBy = _u["dieuphoi"].Id, Note = "Phí cầu đường" });
        if (km > 400) db.Add(new DriverExpense { TripId = t.Id, DriverId = t.DriverId, TypeId = Exp("AN"), Amount = 200_000 * (1 + km / 800), At = end, Status = ExpenseStatus.Approved, DecidedBy = _u["dieuphoi"].Id });
        var l = Math.Round(km * _v[v].FuelNorm / 100 * (0.94m + _r.Next(14) / 100m), 1);
        db.Add(new FuelLog { VehicleId = id, TripId = t.Id, At = end, Liters = l, Amount = Math.Round(l * 19_000), OdometerKm = _odo[id], Station = "Cửa hàng xăng dầu mẫu" });
    }

    private Shipment Ship(TransportMode m, TradeDirection d, string from, string to, string? carrier, string? agent, DateTime etd, DateTime eta, ShipmentStatus st, params TransportOrder[] orders)
    {
        var s = new Shipment { Code = Code("LO", etd.AddDays(-6)), Mode = m, Direction = d, OriginPortId = loc[from].Id, DestPortId = loc[to].Id, CarrierId = carrier is null ? null : _p[carrier].Id, AgentId = agent is null ? null : _p[agent].Id, Etd = etd, Eta = eta, CutOff = etd.AddHours(-24), DocCutOff = etd.AddHours(-36), Status = st, BookingNo = "BKG" + _r.Next(100000, 999999),
            VesselFlight = m switch { TransportMode.Air => "CE " + _r.Next(100, 999), TransportMode.CrossBorder => "29C-888.88", TransportMode.Express => null, _ => new[] { "BIEN DONG STAR", "PACIFIC SAMPLE" }[_r.Next(2)] }, Voyage = m is TransportMode.SeaFcl or TransportMode.SeaLcl ? $"0{_r.Next(10, 99)}{(d == TradeDirection.Export ? "E" : "S")}" : null, CreatedAt = etd.AddDays(-6) };
        if (st >= ShipmentStatus.Departed || _r.Next(2) == 0) s.MasterNo = m switch { TransportMode.Air => Awb(), TransportMode.Express => "TC" + _r.Next(10000000, 99999999), _ => "SMPL" + _r.Next(1000000, 9999999) };
        if (st >= ShipmentStatus.Departed) s.Atd = etd.AddHours(3); if (st >= ShipmentStatus.Arrived) s.Ata = eta.AddHours(5);
        db.Add(s);
        var i = 0;
        foreach (var o in orders)
        {
            db.Add(new ShipmentOrder { ShipmentId = s.Id, OrderId = o.Id, HouseNo = m == TransportMode.Express ? null : $"H{s.Code[3..].Replace("-", "")}{++i}", Freight = d == TradeDirection.Export ? FreightTerm.Prepaid : FreightTerm.Collect });
            if (s.Atd is { } td) Ms(o, MilestoneCode.Departed, td, loc[from].Name, $"{s.VesselFlight} {s.Voyage}".Trim());
            if (s.Ata is { } ta) Ms(o, MilestoneCode.Arrived, ta, loc[to].Name);
        }
        i = 0;
        foreach (var (name, req) in ShipmentService.Checklist(m, d))
            db.Add(new ShipmentDocument { ShipmentId = s.Id, Name = name, Required = req, SortOrder = i++, Status = st >= ShipmentStatus.Closed ? (req ? DocStatus.Approved : DocStatus.Missing) : i <= (st == ShipmentStatus.Booked ? 2 : 4) ? DocStatus.Received : DocStatus.Missing });
        return s;
    }
    private void Cont(Shipment s, int n, DateOnly? gateOut = null, DateOnly? ret = null) { for (var i = 0; i < n; i++) db.Add(new ShipContainer { ShipmentId = s.Id, Number = Container(), Type = "40HC", SealNo = "SL" + _r.Next(100000, 999999), VgmKg = 18000 + _r.Next(50) * 100, FreeDemDays = 5, FreeDetDays = 7, GateOut = gateOut, EmptyReturn = ret }); }
    private void Customs(Shipment s, TransportOrder o, DateTime at, CustomsChannel ch, bool cleared, decimal duty, decimal vat)
    {
        db.Add(new CustomsDeclaration { ShipmentId = s.Id, OrderId = o.Id, Number = $"10{_r.Next(10000, 99999)}{_r.Next(10000, 99999)}", TypeCode = s.Direction == TradeDirection.Export ? "B11" : "A11", CustomsOffice = "Chi cục hải quan mẫu", DeclaredAt = at, Channel = ch, Status = cleared ? CustomsStatus.Cleared : CustomsStatus.Declared, ClearedAt = cleared ? at.AddHours(5) : null, ImportDuty = duty, VatAmount = vat });
        Ms(o, MilestoneCode.CustomsDeclared, at); if (cleared) Ms(o, MilestoneCode.CustomsCleared, at.AddHours(5));
    }

    private void International()
    {
        // các lô đã xong, mỗi tháng một số lô
        for (var m = 4; m >= 1; m--)
        {
            var b = At(_today.AddDays(-30 * m - 12), 9);
            var o1 = Order("KH002", TransportMode.SeaFcl, TradeDirection.Export, "VNCLI", "USLAX", "Quần áo thành phẩm", 820, 11800, 62, b.AddDays(-9), b.AddDays(-3), b.AddDays(27), OrderStatus.Completed, 1, "KCN VSIP, Bình Dương", "Kho người mua, Los Angeles");
            var s1 = Ship(TransportMode.SeaFcl, TradeDirection.Export, "VNCLI", "USLAX", "HT01", "DL02", b, b.AddDays(22), ShipmentStatus.Closed, o1); Cont(s1, 1); Customs(s1, o1, b.AddDays(-1), CustomsChannel.Green, true, 0, 0);
            Haul(o1, TripLeg.FirstMile, b.AddDays(-2)); o1.DeliveredAt = b.AddDays(m == 2 ? 29 : 25); Ms(o1, MilestoneCode.Delivered, o1.DeliveredAt.Value, "Los Angeles");
            if (o1.DeliveredAt > _now) { o1.Status = OrderStatus.InTransit; o1.DeliveredAt = null; }
            Chg(ChargeSide.Revenue, "KH002", "CUOC", "Cước biển Cát Lái → Los Angeles 40HC", b, 1, 2450, "USD", 0, o1); Chg(ChargeSide.Revenue, "KH002", "THC", "THC 40HC", b, 1, 190, "USD", 8, o1); Chg(ChargeSide.Revenue, "KH002", "HQ", "Dịch vụ hải quan xuất", b, 1, 1_800_000, o: o1);
            Chg(ChargeSide.Cost, "HT01", "CUOC", "Cước biển 40HC", b, 1, 2100, "USD", 0, sh: s1); Chg(ChargeSide.Cost, "HT01", "THC", "THC 40HC", b, 1, 165, "USD", 8, sh: s1);

            var c = b.AddDays(4);
            var o2 = Order("KH001", TransportMode.Air, TradeDirection.Export, "SGN", "NRT", "Bo mạch điện tử", 24, 310, 1.6m, c.AddDays(-3), c.AddDays(-1), c.AddDays(3), OrderStatus.Completed, 0, "Khu công nghệ cao, TP.HCM", "Nhà máy khách, Narita");
            var o3 = Order("KH005", TransportMode.Air, TradeDirection.Export, "SGN", "NRT", "Thiết bị đo", 6, 85, 0.7m, c.AddDays(-3), c.AddDays(-1), c.AddDays(3), OrderStatus.Completed, 0, "Khu công nghệ cao, TP.HCM", "Phòng thí nghiệm, Narita");
            var s2 = Ship(TransportMode.Air, TradeDirection.Export, "SGN", "NRT", "HB01", null, c, c.AddHours(6), ShipmentStatus.Closed, o2, o3); Customs(s2, o2, c.AddHours(-9), CustomsChannel.Green, true, 0, 0);
            foreach (var o in new[] { o2, o3 }) { o.DeliveredAt = c.AddDays(2); Ms(o, MilestoneCode.PickedUp, c.AddDays(-1), "TP.HCM"); Ms(o, MilestoneCode.Delivered, o.DeliveredAt.Value, "Narita"); }
            Chg(ChargeSide.Revenue, "KH001", "CUOC", "Cước hàng không SGN → NRT", c, o2.ChargeableQty, 2.9m, "USD", 0, o2); Chg(ChargeSide.Revenue, "KH005", "CUOC", "Cước hàng không SGN → NRT", c, o3.ChargeableQty, 3.4m, "USD", 0, o3); Chg(ChargeSide.Revenue, "KH001", "BL", "Phí AWB", c, 1, 25, "USD", 8, o2);
            Chg(ChargeSide.Cost, "HB01", "CUOC", "Cước hàng không", c, o2.ChargeableQty + o3.ChargeableQty, 2.4m, "USD", 0, sh: s2);

            var e = b.AddDays(9);
            var o4 = Order("KH001", TransportMode.SeaFcl, TradeDirection.Import, "CNSHA", "VNCLI", "Vỏ nhựa linh kiện", 640, 14200, 58, e.AddDays(-14), e.AddDays(-9), e.AddDays(4), OrderStatus.Completed, 1, "Nhà máy đối tác, Thượng Hải", "Khu công nghệ cao, TP.HCM");
            var s3 = Ship(TransportMode.SeaFcl, TradeDirection.Import, "CNSHA", "VNCLI", "HT02", "DL01", e.AddDays(-7), e, ShipmentStatus.Closed, o4); Cont(s3, 1, VnTime.DateOf(e.AddDays(2)), VnTime.DateOf(e.AddDays(6))); Customs(s3, o4, e.AddDays(1), m == 3 ? CustomsChannel.Yellow : CustomsChannel.Green, true, 0, 98_000_000);
            Haul(o4, TripLeg.LastMile, e.AddDays(2)); 
            Chg(ChargeSide.Revenue, "KH001", "CUOC", "Cước biển Thượng Hải → Cát Lái 40HC", e, 1, 620, "USD", 0, o4); Chg(ChargeSide.Revenue, "KH001", "THC", "THC 40HC", e, 1, 190, "USD", 8, o4); Chg(ChargeSide.Revenue, "KH001", "HQ", "Dịch vụ hải quan nhập", e, 1, 2_200_000, o: o4); Chg(ChargeSide.Revenue, "KH001", "CUOC", "Kéo container Cát Lái → Thủ Đức", e, 1, 3_600_000, o: o4);
            Chg(ChargeSide.Cost, "HT02", "CUOC", "Cước biển và phí địa phương", e, 1, 690, "USD", 0, sh: s3);
        }

        // đang chạy
        var n = At(_today, 9);
        var a1 = Order("KH002", TransportMode.SeaFcl, TradeDirection.Export, "VNCLI", "DEHAM", "Áo khoác xuất khẩu", 1500, 23500, 128, n.AddDays(-20), n.AddDays(-14), n.AddDays(20), OrderStatus.InTransit, 2, "KCN VSIP, Bình Dương", "Trung tâm phân phối, Hamburg");
        var t1 = Ship(TransportMode.SeaFcl, TradeDirection.Export, "VNCLI", "DEHAM", "HT01", "DL02", n.AddDays(-11), n.AddDays(17), ShipmentStatus.Departed, a1); Cont(t1, 2); Customs(t1, a1, n.AddDays(-12), CustomsChannel.Green, true, 0, 0); Haul(a1, TripLeg.FirstMile, n.AddDays(-13));
        Chg(ChargeSide.Revenue, "KH002", "CUOC", "Cước biển Cát Lái → Hamburg 40HC", n.AddDays(-11), 2, 2900, "USD", 0, a1); Chg(ChargeSide.Cost, "HT01", "CUOC", "Cước biển 40HC", n.AddDays(-11), 2, 2480, "USD", 0, sh: t1);
        var a2 = Order("KH001", TransportMode.SeaFcl, TradeDirection.Import, "CNSHA", "VNCLI", "Màn hình LCD", 420, 9800, 60, n.AddDays(-16), n.AddDays(-12), n.AddDays(2), OrderStatus.InTransit, 1, "Nhà máy đối tác, Thượng Hải", "Khu công nghệ cao, TP.HCM");
        var t2 = Ship(TransportMode.SeaFcl, TradeDirection.Import, "CNSHA", "VNCLI", "HT02", "DL01", n.AddDays(-10), n.AddDays(-4), ShipmentStatus.Arrived, a2); Cont(t2, 1); Customs(t2, a2, n.AddDays(-2), CustomsChannel.Yellow, false, 21_000_000, 164_000_000);
        Chg(ChargeSide.Revenue, "KH001", "CUOC", "Cước biển Thượng Hải → Cát Lái 40HC", n.AddDays(-4), 1, 620, "USD", 0, a2); Chg(ChargeSide.Revenue, "KH001", "HQ", "Dịch vụ hải quan nhập", n.AddDays(-2), 1, 2_200_000, o: a2); Chg(ChargeSide.Cost, "HT02", "CUOC", "Cước biển và phí địa phương", n.AddDays(-4), 1, 690, "USD", 0, sh: t2);
        var a3 = Order("KH003", TransportMode.SeaLcl, TradeDirection.Import, "CNSHA", "VNCLI", "Máy đóng gói", 3, 1250, 4.6m, n.AddDays(-8), n.AddDays(-3), n.AddDays(12), OrderStatus.Planned); var a4 = Order("KH004", TransportMode.SeaLcl, TradeDirection.Import, "CNSHA", "VNCLI", "Phụ kiện nội thất", 40, 860, 3.1m, n.AddDays(-7), n.AddDays(-3), n.AddDays(12), OrderStatus.Planned);
        Ship(TransportMode.SeaLcl, TradeDirection.Import, "CNSHA", "VNCLI", "HT02", "DL01", n.AddDays(1).AddHours(8), n.AddDays(8), ShipmentStatus.Booked, a3, a4);
        var a5 = Order("KH002", TransportMode.CrossBorder, TradeDirection.Export, "KHO-HN", "CNPIN", "Vải cuộn", 90, 6400, 31, n.AddDays(-4), n.AddDays(1), n.AddDays(4), OrderStatus.Confirmed, 0, null, "Kho Bằng Tường, Quảng Tây");
        var a6 = Order("KH005", TransportMode.Express, TradeDirection.Export, "SGN", "NRT", "Mẫu thiết bị", 2, 14, 0.12m, n.AddDays(-2), n.AddDays(-1), n.AddDays(3), OrderStatus.InTransit, 0, "Quận 3, TP.HCM", "Văn phòng khách, Tokyo"); Ship(TransportMode.Express, TradeDirection.Export, "SGN", "NRT", "CP01", null, n.AddDays(-1), n.AddDays(2), ShipmentStatus.Departed, a6);
        Order("KH001", TransportMode.Air, TradeDirection.Export, "SGN", "FRA", "Cảm biến công nghiệp", 18, 240, 1.9m, n.AddDays(-1), n.AddDays(1), n.AddDays(6), OrderStatus.Confirmed, 0, "Khu công nghệ cao, TP.HCM", "Kho khách, Frankfurt");
        Order("KH002", TransportMode.SeaFcl, TradeDirection.Export, "VNCLI", "USLAX", "Quần áo thành phẩm", 780, 11200, 61, n.AddHours(-20), n.AddDays(3), n.AddDays(35), OrderStatus.Confirmed, 1, "KCN VSIP, Bình Dương", "Kho người mua, Los Angeles"); _ = a5;
    }

    private void Haul(TransportOrder o, TripLeg leg, DateTime start)
    {
        var v = 5 + _r.Next(2); var end = start.AddHours(6);
        if (end < _now) Own(v, [(o, leg)], start, end, 70);
    }

    private void Running()
    {
        var n = At(_today, 7);
        var o1 = Order("KH001", TransportMode.Ftl, TradeDirection.Domestic, "KHO-TD", "KHO-HN", "Linh kiện điện tử", 120, 4200, 18, n.AddDays(-3), n.AddDays(-1), n.AddDays(1).AddHours(6), OrderStatus.InTransit);
        var t1 = NewTrip(1, null, n.AddDays(-1), n.AddDays(1).AddHours(6), TripStatus.InProgress); t1.StartedAt = n.AddDays(-1); t1.StartOdometer = _odo[_v[1].Id]; t1.LastLat = 16.46; t1.LastLng = 107.59; t1.LastPositionAt = _now.AddMinutes(-12); Stops(t1, [(o1, TripLeg.Full)], 1, n.AddDays(-1), n.AddDays(1));
        db.Add(new DriverExpense { TripId = t1.Id, DriverId = t1.DriverId, TypeId = Exp("CD"), Amount = 640_000, At = _now.AddHours(-5), Note = "Cầu đường đoạn đầu" }); Chg(ChargeSide.Revenue, "KH001", "CUOC", "Cước nguyên chuyến 5T", n, 1, 19_500_000, o: o1);
        var o2 = Order("KH003", TransportMode.Ltl, TradeDirection.Domestic, "KHO-TD", "KHO-CT", "Thực phẩm đóng gói", 60, 1300, 5.5m, n.AddDays(-1), n.AddDays(1), n.AddDays(1).AddHours(10), OrderStatus.Planned); var o3 = Order("KH005", TransportMode.Ltl, TradeDirection.Domestic, "KHO-TD", "KHO-CT", "Vật tư y tế", 25, 420, 2.1m, n.AddDays(-1), n.AddDays(1), n.AddDays(1).AddHours(10), OrderStatus.Planned);
        var t2 = NewTrip(0, null, n.AddDays(1), n.AddDays(1).AddHours(9), TripStatus.Assigned); Stops(t2, [(o2, TripLeg.Full), (o3, TripLeg.Full)], 0, n.AddDays(1), n.AddDays(1).AddHours(9));
        Chg(ChargeSide.Revenue, "KH003", "CUOC", "Cước hàng ghép", n, o2.ChargeableQty, 1_300, o: o2); Chg(ChargeSide.Revenue, "KH005", "CUOC", "Cước hàng ghép", n, 1, 546_000, o: o3);
        // chờ xếp xe
        Order("KH004", TransportMode.Ftl, TradeDirection.Domestic, "NM-BD", "KHO-DN", "Bàn ghế gỗ", 80, 5600, 34, n.AddDays(-1), n.AddDays(1), n.AddDays(3), OrderStatus.Confirmed); Order("KH002", TransportMode.Ltl, TradeDirection.Domestic, "KHO-TD", "ST-NT", "Quần áo thành phẩm", 35, 540, 3.4m, n.AddHours(-10), n.AddDays(1), n.AddDays(2), OrderStatus.Confirmed); Order("KH003", TransportMode.Ltl, TradeDirection.Domestic, "KHO-TD", "ST-NT", "Gia vị đóng thùng", 48, 760, 2.6m, n.AddHours(-9), n.AddDays(1), n.AddDays(2), OrderStatus.Confirmed);
        // trễ hẹn và chờ xác nhận
        var late = Order("KH005", TransportMode.Ftl, TradeDirection.Domestic, "KHO-TD", "KHO-DN", "Giường bệnh", 40, 3100, 24, n.AddDays(-4), n.AddDays(-2), n.AddHours(-9), OrderStatus.InTransit); var t3 = NewTrip(2, null, n.AddDays(-2), n.AddDays(1), TripStatus.InProgress); t3.StartedAt = n.AddDays(-2); t3.LastLat = 14.52; t3.LastLng = 108.95; t3.LastPositionAt = _now.AddMinutes(-35); Stops(t3, [(late, TripLeg.Full)], 1, n.AddDays(-2), n.AddDays(1));
        Ms(late, MilestoneCode.Exception, _now.AddHours(-8), "Quảng Ngãi", "Xe chờ sửa phanh, dự kiến chậm nửa ngày"); Chg(ChargeSide.Revenue, "KH005", "CUOC", "Cước nguyên chuyến 5T", n, 1, 12_000_000, o: late);
        var rq = Order("KH001", TransportMode.Ltl, TradeDirection.Domestic, "KHO-TD", "KHO-HN", "Tai nghe đóng thùng", 22, 310, 1.9m, _now.AddHours(-2), n.AddDays(2), n.AddDays(5), OrderStatus.Requested); rq.FromCustomerApp = true;
    }

    private void Quotes()
    {
        Quotation Q(string cust, TransportMode m, TradeDirection d, string a, string b, string cargo, decimal kg, decimal cbm, int cont, QuoteStatus st, int age, int valid, params (string Fee, string Desc, decimal Qty, string Unit, decimal Price, string Cur, decimal Vat)[] lines)
        {
            var at = _now.AddDays(-age);
            var q = new Quotation { Code = Code("BG", at), CustomerId = _p[cust].Id, Mode = m, Direction = d, OriginId = loc[a].Id, DestinationId = loc[b].Id, CargoDescription = cargo, GrossKg = kg, Cbm = cbm, Containers = cont, ContainerType = cont > 0 ? "40HC" : null, ChargeableQty = Chargeable.Of(m, kg, cbm, cont), ValidUntil = _today.AddDays(valid), Status = st, CreatedAt = at, SalesUserId = _p[cust].SalesUserId, TransitDays = m == TransportMode.SeaFcl ? 22 : 3, Terms = "Giá chưa gồm thuế nhập khẩu, phí lưu bãi và phí phát sinh ngoài phạm vi báo giá." };
            var i = 0; foreach (var l in lines) q.Lines.Add(new QuotationLine { QuotationId = q.Id, ChargeCodeId = Fee(l.Fee), Description = l.Desc, Quantity = l.Qty, Unit = l.Unit, UnitPrice = l.Price, Currency = l.Cur, ExchangeRate = l.Cur == "USD" ? 26_300 : 1, VatRate = l.Vat, SortOrder = i++ });
            q.TotalVnd = q.Lines.Sum(l => l.AmountVnd + l.VatVnd); db.Add(q); return q;
        }
        Q("KH001", TransportMode.Air, TradeDirection.Export, "SGN", "NRT", "Bo mạch điện tử", 450, 2.4m, 0, QuoteStatus.Sent, 1, 2, ("CUOC", "Cước hàng không SGN → NRT", 450, "kg", 2.9m, "USD", 0), ("BL", "Phí AWB", 1, "bộ", 25, "USD", 8), ("HQ", "Dịch vụ hải quan xuất", 1, "tờ khai", 1_500_000, "VND", 8));
        Q("KH002", TransportMode.SeaFcl, TradeDirection.Export, "VNCLI", "USLAX", "Quần áo thành phẩm", 23000, 122, 2, QuoteStatus.Sent, 3, 12, ("CUOC", "Cước biển Cát Lái → Los Angeles", 2, "cont", 2450, "USD", 0), ("THC", "THC 40HC", 2, "cont", 190, "USD", 8));
        Q("KH004", TransportMode.Ftl, TradeDirection.Domestic, "NM-BD", "KHO-HN", "Tủ gỗ", 11000, 48, 0, QuoteStatus.Draft, 0, 14, ("CUOC", "Cước nguyên chuyến 15T Bình Dương → Hà Nội", 1, "chuyến", 34_500_000, "VND", 8));
        Q("KH003", TransportMode.SeaLcl, TradeDirection.Import, "CNSHA", "VNCLI", "Máy đóng gói", 1250, 4.6m, 0, QuoteStatus.Rejected, 25, -10, ("CUOC", "Cước LCL", 4.6m, "RT", 28, "USD", 0)).RejectReason = "Đã chọn đơn vị khác";
    }

    /// <summary>Bảng kê theo tháng: tháng cũ đã trả đủ, tháng trước còn nợ, có một khoản khách báo đã chuyển.</summary>
    private void Statements()
    {
        var closed = _orders.Where(o => o.Status == OrderStatus.Completed && o.DeliveredAt is not null).ToDictionary(o => o.Id, o => VnTime.DateOf(o.DeliveredAt!.Value)); var thisMonth = new DateOnly(_today.Year, _today.Month, 1);
        for (var m = 5; m >= 1; m--)
        {
            var from = thisMonth.AddMonths(-m); var to = from.AddMonths(1).AddDays(-1); var date = to.AddDays(3) > _today ? _today : to.AddDays(3);
            foreach (var (kind, list) in new[] { (StatementKind.Receivable, _charges.Where(c => c.Side == ChargeSide.Revenue && c.OrderId is { } o && closed.TryGetValue(o, out var d) && d >= from && d <= to)), (StatementKind.Payable, _charges.Where(c => c.Side == ChargeSide.Cost && c.Date >= from && c.Date <= to)) })
                foreach (var g in list.Where(c => c.StatementId is null).GroupBy(c => c.PartnerId).ToList())
                {
                    var p = _p.Values.First(x => x.Id == g.Key); var at = At(date, 10);
                    var s = new Statement { Code = Code(kind == StatementKind.Receivable ? "PT" : "TR", at), Kind = kind, PartnerId = g.Key, Date = date, DueDate = date.AddDays(p.PaymentTermDays), Amount = g.Sum(c => c.AmountVnd), Vat = g.Sum(c => c.VatVnd), PaymentRef = "VC" + Rnd(8), CreatedAt = at, Status = StatementStatus.Issued };
                    s.Total = s.Amount + s.Vat; db.Add(s); foreach (var c in g) c.StatementId = s.Id;
                    var pay = m >= 3 ? s.Total : m == 2 ? (p.Code is "KH003" or "KH004" ? Math.Round(s.Total / 2, 0) : s.Total) : 0;
                    if (pay > 0) { db.Add(new Payment { StatementId = s.Id, Amount = pay, PaidOn = s.DueDate < _today ? s.DueDate : _today, Method = PaymentMethod.BankTransfer, Reference = s.PaymentRef, Status = PaymentStatus.Confirmed, ConfirmedBy = _u["ketoan"].Id, CreatedAt = at.AddDays(5) }); s.Paid = pay; s.Status = pay >= s.Total ? StatementStatus.Paid : StatementStatus.PartiallyPaid; }
                    else if (kind == StatementKind.Receivable && p.Code == "KH002") db.Add(new Payment { StatementId = s.Id, Amount = s.Total, PaidOn = _today, Method = PaymentMethod.BankTransfer, Reference = s.PaymentRef, ReportedByCustomer = true });
                }
        }
    }

    // ---------------- file đính kèm mẫu ----------------

    private async Task AttachAsync(string ownerType, Guid ownerId, string fileName, string contentType, byte[] bytes, string? category, CancellationToken ct)
    {
        var key = await storage.SaveAsync(new MemoryStream(bytes), $"{ownerType}/{ownerId:N}", fileName, ct);
        db.Add(new Attachment { OwnerType = ownerType, OwnerId = ownerId, FileName = fileName, ContentType = contentType, Size = bytes.Length, StorageKey = key, Category = category });
    }

    private async Task FilesAsync(CancellationToken ct)
    {
        var company = "Cong ty CP Logistics Mau";
        // đơn đã giao: biên bản giao nhận (khách xem được), vài đơn có hợp đồng nội bộ
        var delivered = _orders.Where(o => o.Status is OrderStatus.Delivered or OrderStatus.Completed).OrderByDescending(o => o.DeliveredAt).Take(12).ToList();
        foreach (var (o, i) in delivered.Select((o, i) => (o, i)))
        {
            await AttachAsync(EntityTypes.Order, o.Id, $"Bien ban giao nhan {o.Code}.pdf", "application/pdf",
                DemoFiles.Pdf($"BIEN BAN GIAO NHAN {o.Code}", company, $"Khach hang: {_p.Values.First(p => p.Id == o.CustomerId).Name}", $"Hang hoa: {o.CargoDescription}",
                    $"So kien: {o.Packages} - Trong luong: {o.GrossKg:N0} kg", $"Giao luc: {o.DeliveredAt?.AddHours(7):HH:mm dd/MM/yyyy}", "Nguoi nhan da ky xac nhan."), null, ct);
            if (i % 4 == 0)
                await AttachAsync(EntityTypes.Order, o.Id, $"Hop dong van chuyen {o.Code}.pdf", "application/pdf", DemoFiles.Pdf($"HOP DONG VAN CHUYEN {o.Code}", company, "Ban noi bo, khach hang khong xem duoc."), AttachmentService.InternalCategory, ct);
        }
        // điểm dừng đã xong: ảnh chụp giao hàng
        var stops = await db.Set<TripStop>().Where(s => s.Status == StopStatus.Done).OrderByDescending(s => s.DoneAt).Take(10).Select(s => s.Id).ToListAsync(ct);
        foreach (var (id, i) in stops.Select((id, i) => (id, i)))
            await AttachAsync(EntityTypes.TripStop, id, $"anh-giao-hang-{i + 1}.png", "image/png", DemoFiles.Png(320, 240, ((byte)(90 + i * 12), (byte)140, (byte)(200 - i * 8)), i), "photo", ct);
        // chi phí tài xế: ảnh hoá đơn, biên lai
        var expenses = await db.Set<DriverExpense>().OrderByDescending(e => e.At).Take(10).Select(e => e.Id).ToListAsync(ct);
        foreach (var (id, i) in expenses.Select((id, i) => (id, i)))
            await AttachAsync(EntityTypes.Expense, id, $"hoa-don-{i + 1}.png", "image/png", DemoFiles.Png(240, 320, ((byte)250, (byte)(245 - i * 5), (byte)220), 100 + i), "photo", ct);
        // chứng từ lô quốc tế đã nhận
        var docs = await db.Set<ShipmentDocument>().Where(d => d.Status != DocStatus.Missing).Select(d => new { d.Id, d.Name, d.DocNo }).Take(20).ToListAsync(ct);
        foreach (var d in docs)
            await AttachAsync(EntityTypes.ShipmentDoc, d.Id, $"{d.Name} {d.DocNo}".Trim() + ".pdf", "application/pdf", DemoFiles.Pdf(d.Name.ToUpperInvariant(), $"So: {d.DocNo ?? "(chua co so)"}", company), null, ct);
        // xe: giấy đăng kiểm
        foreach (var v in _v)
            await AttachAsync(EntityTypes.Vehicle, v.Id, $"Giay dang kiem {v.Plate}.pdf", "application/pdf", DemoFiles.Pdf($"GIAY CHUNG NHAN KIEM DINH {v.Plate}", $"Loai xe: {v.Type} - {v.Brand} {v.Year}", $"Han kiem dinh: {v.InspectionExpiry:dd/MM/yyyy}"), null, ct);
    }

    // ---------------- báo cáo động mẫu ----------------

    private void CustomReports()
    {
        void R(string name, string group, string desc, string sql, string ps, params string[] viewRoles) => db.Add(new CustomReport { Name = name, Group = group, Description = desc, Sql = sql, ParamsJson = ps, ViewRoleIds = [.. viewRoles.Select(r => roles[r].Id)] });
        const string period = """[{"name":"tu_ngay","label":"Từ ngày","type":"date"},{"name":"den_ngay","label":"Đến ngày","type":"date"}]""";
        R("Doanh thu theo khách hàng (SQL)", "Báo cáo động mẫu", "Ví dụ báo cáo động: doanh thu, số đơn theo khách hàng trong kỳ.", """
            SELECT d.doi_tac AS khach_hang,
                   count(DISTINCT d.so_don) AS so_don,
                   sum(d.so_tien_vnd) AS doanh_thu,
                   d.sales_user_id
            FROM report.doanh_thu_chi_phi d
            WHERE d.loai = 'Doanh thu' AND d.ngay BETWEEN @tu_ngay AND @den_ngay
            GROUP BY d.doi_tac, d.sales_user_id
            ORDER BY doanh_thu DESC
            """, period);
        R("Tỷ lệ trễ hẹn theo tuyến", "Báo cáo động mẫu", "Đơn giao trong kỳ theo vùng đi → vùng đến: số đơn, số đơn trễ, tỷ lệ trễ.", """
            SELECT coalesce(vung_di, '?') || ' → ' || coalesce(vung_den, '?') AS tuyen,
                   count(*) AS so_don,
                   count(*) FILTER (WHERE tre_hen) AS so_don_tre,
                   round(100.0 * count(*) FILTER (WHERE tre_hen) / count(*), 1) AS ty_le_tre,
                   sales_user_id
            FROM report.don_hang
            WHERE ngay_giao BETWEEN @tu_ngay AND @den_ngay
            GROUP BY 1, sales_user_id
            ORDER BY ty_le_tre DESC, so_don DESC
            """, period);
        R("Chi phí nhiên liệu theo xe theo tháng", "Báo cáo động mẫu", "Số lít, số tiền nhiên liệu từng xe theo tháng, 6 tháng gần nhất.", """
            SELECT bien_so, to_char(ngay, 'MM/YYYY') AS thang,
                   sum(so_lit) AS so_lit, sum(so_tien) AS so_tien, count(*) AS so_lan_do
            FROM report.nhien_lieu
            WHERE ngay >= date_trunc('month', report.hom_nay()) - interval '5 months'
            GROUP BY bien_so, date_trunc('month', ngay), to_char(ngay, 'MM/YYYY')
            ORDER BY bien_so, date_trunc('month', ngay)
            """, "[]", "ADMIN", "GIAMDOC", "KETOAN");
    }
}
