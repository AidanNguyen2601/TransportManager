using System.Text.Json;
using TransportManager.Modules.Core.Domain;
using TransportManager.SharedKernel;
using Microsoft.EntityFrameworkCore;

namespace TransportManager.Modules.Core.Application;

/// <summary>Sinh số chứng từ dạng PREFIX-yyMM-0001. Tăng nguyên tử nên không trùng khi nhiều người tạo cùng lúc.</summary>
public static class Numbering
{
    public static async Task<string> NextAsync(IAppDb db, string prefix, DateOnly date, CancellationToken ct = default)
    {
        var key = $"{prefix}-{date:yyMM}";
        var n = await db.Database.SqlQuery<int>($"INSERT INTO core.number_sequences (key, value) VALUES ({key}, 1) ON CONFLICT (key) DO UPDATE SET value = core.number_sequences.value + 1 RETURNING value").ToListAsync(ct);
        return $"{key}-{n[0]:0000}";
    }
}

public sealed record PartnerOption(Guid Id, string Code, string Name, CarrierKind Carrier)
{
    public override string ToString() => $"{Code} · {Name}";
}

public sealed class PartnerService(IAppDbFactory dbf, ICurrentUser me, IDataScope scope)
{
    public static string CarrierName(CarrierKind k) => k switch
    {
        CarrierKind.None => "—", CarrierKind.Trucking => "Nhà xe", CarrierKind.ShippingLine => "Hãng tàu", CarrierKind.Airline => "Hãng bay",
        CarrierKind.Express => "Chuyển phát nhanh", CarrierKind.Agent => "Đại lý / co-loader", CarrierKind.CustomsBroker => "Đại lý hải quan", _ => "Nhà cung cấp khác"
    };

    public async Task<PagedResult<Partner>> ListAsync(string? search, bool? customers, CarrierKind? carrier, int page, int pageSize = 30, CancellationToken ct = default)
    {
        me.RequireAny(Permissions.PartnerManage, Permissions.SalesView, Permissions.OrderView, Permissions.FinanceView);
        await using var db = dbf.Create();
        var q = db.Set<Partner>().AsNoTracking();
        q = await ScopedAsync(q, ct);
        if (customers == true) q = q.Where(x => x.IsCustomer);
        if (customers == false) q = q.Where(x => x.Carrier != CarrierKind.None);
        if (carrier is { } k) q = q.Where(x => x.Carrier == k);
        if (!string.IsNullOrWhiteSpace(search))
        {
            var p = $"%{TextUtil.Normalize(search)}%";
            q = q.Where(x => EF.Functions.ILike(EF.Functions.Unaccent(x.Name), p) || EF.Functions.ILike(x.Code, p)
                             || (x.TaxCode != null && EF.Functions.ILike(x.TaxCode, p)) || (x.Phone != null && EF.Functions.ILike(x.Phone, p)));
        }
        return await q.OrderBy(x => x.Name).ToPagedAsync(page, pageSize, ct);
    }

    public async Task<List<PartnerOption>> OptionsAsync(bool customers, CancellationToken ct = default)
    {
        if (!me.IsStaff()) throw new ForbiddenException();
        await using var db = dbf.Create();
        var q = db.Set<Partner>().AsNoTracking().Where(x => x.IsActive && (customers ? x.IsCustomer : x.Carrier != CarrierKind.None));
        if (customers) q = await ScopedAsync(q, ct);
        return await q
            .OrderBy(x => x.Name).Select(x => new PartnerOption(x.Id, x.Code, x.Name, x.Carrier)).ToListAsync(ct);
    }

    public async Task<Partner> GetAsync(Guid id, CancellationToken ct = default)
    {
        me.RequireAny(Permissions.PartnerManage, Permissions.SalesView, Permissions.OrderView, Permissions.FinanceView);
        await using var db = dbf.Create();
        return await (await ScopedAsync(db.Set<Partner>().AsNoTracking(), ct)).FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw new NotFoundException("đối tác");
    }

    /// <summary>Phạm vi dữ liệu: khách hàng chỉ thấy khi mình (hoặc phòng ban) phụ trách; nhà cung cấp thuần thì ai cũng thấy.</summary>
    private async Task<IQueryable<Partner>> ScopedAsync(IQueryable<Partner> q, CancellationToken ct)
    {
        var owners = (await scope.OwnersAsync(ct)).AsNullable();
        return owners is null ? q : q.Where(x => !x.IsCustomer || owners.Contains(x.SalesUserId));
    }

    public async Task<Guid> SaveAsync(Partner m, CancellationToken ct = default)
    {
        me.Require(Permissions.PartnerManage);
        new Guard().NotEmpty(m.Code, "Code", "Mã").NotEmpty(m.Name, "Name", "Tên")
            .Require(m.IsCustomer || m.Carrier != CarrierKind.None, "IsCustomer", "Chọn là khách hàng, nhà cung cấp hoặc cả hai.")
            .Require(m.CountryCode != "VN" || string.IsNullOrWhiteSpace(m.TaxCode) || System.Text.RegularExpressions.Regex.IsMatch(m.TaxCode.Trim(), @"^\d{10}(-\d{3})?$|^\d{12}$"), "TaxCode", "Mã số thuế Việt Nam gồm 10 số, 10 số-3 số hoặc 12 số.")
            .Require(m.CreditLimit >= 0 && m.PaymentTermDays is >= 0 and <= 365, "CreditLimit", "Hạn mức và số ngày nợ không hợp lệ.")
            .Require(System.Text.RegularExpressions.Regex.IsMatch(m.CountryCode ?? "", "^[A-Za-z]{2}$"), "CountryCode", "Mã quốc gia gồm 2 chữ cái (VN, CN, US...).").ThrowIfInvalid();
        await using var db = dbf.Create();
        var code = m.Code.Trim().ToUpperInvariant();
        if (await db.Set<Partner>().AnyAsync(x => x.Code == code && x.Id != m.Id, ct)) throw new ValidationException("Mã đã tồn tại.");
        var e = await (await ScopedAsync(db.Set<Partner>(), ct)).FirstOrDefaultAsync(x => x.Id == m.Id, ct);
        if (e is null)
        {
            if (m.Id != Guid.Empty && await db.Set<Partner>().AnyAsync(x => x.Id == m.Id, ct)) throw new ForbiddenException("Khách hàng này không thuộc phạm vi bạn phụ trách.");
            e = new Partner(); db.Set<Partner>().Add(e);
        }
        e.Code = code; e.Name = m.Name.Trim(); e.IsCustomer = m.IsCustomer; e.Carrier = m.Carrier; e.TaxCode = TextUtil.Trim(m.TaxCode); e.CountryCode = m.CountryCode!.ToUpperInvariant();
        e.Address = TextUtil.Trim(m.Address); e.ContactName = TextUtil.Trim(m.ContactName); e.Phone = TextUtil.Trim(m.Phone); e.Email = TextUtil.Trim(m.Email);
        e.BankAccount = TextUtil.Trim(m.BankAccount); e.CreditLimit = m.CreditLimit; e.PaymentTermDays = m.PaymentTermDays; e.SalesUserId = m.SalesUserId ?? (m.IsCustomer ? me.UserId : null); e.Note = TextUtil.Trim(m.Note); e.IsActive = m.IsActive;
        await db.SaveChangesAsync(ct);
        return e.Id;
    }
}

public sealed record LocationOption(Guid Id, string Code, string Name, LocationKind Kind, string CountryCode, string Zone, string? Address, string? ContactName, string? Phone)
{
    public override string ToString() => $"{Code} · {Name}";
}

public sealed class LocationService(IAppDbFactory dbf, ICurrentUser me)
{
    public static string KindName(LocationKind k) => k switch
    {
        LocationKind.Address => "Địa chỉ", LocationKind.Warehouse => "Kho", LocationKind.SeaPort => "Cảng biển", LocationKind.Airport => "Sân bay", _ => "Cửa khẩu"
    };

    public async Task<List<LocationOption>> OptionsAsync(CancellationToken ct = default)
    {
        me.RequireUserId();
        await using var db = dbf.Create();
        var q = db.Set<Location>().AsNoTracking().Where(x => x.IsActive);
        var staff = me.IsStaff();
        if (!staff) q = q.Where(x => x.Kind != LocationKind.Address);   // khách chỉ thấy cảng, sân bay, cửa khẩu, kho; không thấy địa chỉ và liên hệ của khách khác
        return await q.OrderBy(x => x.CountryCode != "VN").ThenBy(x => x.Code)
            .Select(x => new LocationOption(x.Id, x.Code, x.Name, x.Kind, x.CountryCode, x.Zone, staff ? x.Address : null, staff ? x.ContactName : null, staff ? x.Phone : null)).ToListAsync(ct);
    }

    public async Task<PagedResult<Location>> ListAsync(string? search, LocationKind? kind, int page, int pageSize = 40, CancellationToken ct = default)
    {
        if (!me.IsStaff()) throw new ForbiddenException();
        await using var db = dbf.Create();
        var q = db.Set<Location>().AsNoTracking();
        if (kind is { } k) q = q.Where(x => x.Kind == k);
        if (!string.IsNullOrWhiteSpace(search))
        {
            var p = $"%{TextUtil.Normalize(search)}%";
            q = q.Where(x => EF.Functions.ILike(EF.Functions.Unaccent(x.Name), p) || EF.Functions.ILike(x.Code, p) || EF.Functions.ILike(x.Zone, p));
        }
        return await q.OrderBy(x => x.CountryCode).ThenBy(x => x.Code).ToPagedAsync(page, pageSize, ct);
    }

    public async Task SaveAsync(Location m, CancellationToken ct = default)
    {
        me.Require(Permissions.Setup);
        new Guard().NotEmpty(m.Code, "Code", "Mã").NotEmpty(m.Name, "Name", "Tên").NotEmpty(m.Zone, "Zone", "Vùng giá")
            .Require(System.Text.RegularExpressions.Regex.IsMatch(m.CountryCode ?? "", "^[A-Za-z]{2}$"), "CountryCode", "Mã quốc gia gồm 2 chữ cái.")
            .Require(m.Lat is null or (>= -90 and <= 90) && m.Lng is null or (>= -180 and <= 180), "Lat", "Toạ độ không hợp lệ.").ThrowIfInvalid();
        await using var db = dbf.Create();
        var code = m.Code.Trim().ToUpperInvariant();
        if (await db.Set<Location>().AnyAsync(x => x.Code == code && x.Id != m.Id, ct)) throw new ValidationException("Mã địa điểm đã tồn tại.");
        var e = await db.Set<Location>().FirstOrDefaultAsync(x => x.Id == m.Id, ct);
        if (e is null) { e = new Location(); db.Set<Location>().Add(e); }
        e.Code = code; e.Name = m.Name.Trim(); e.Kind = m.Kind; e.CountryCode = m.CountryCode!.ToUpperInvariant(); e.Zone = m.Zone.Trim().ToUpperInvariant();
        e.Address = TextUtil.Trim(m.Address); e.ContactName = TextUtil.Trim(m.ContactName); e.Phone = TextUtil.Trim(m.Phone); e.Lat = m.Lat; e.Lng = m.Lng; e.IsActive = m.IsActive;
        await db.SaveChangesAsync(ct);
    }

    // ---------- Tỷ giá ----------
    public async Task<List<ExchangeRate>> RatesAsync(CancellationToken ct = default)
    {
        if (!me.IsStaff()) throw new ForbiddenException();
        await using var db = dbf.Create();
        return await db.Set<ExchangeRate>().AsNoTracking().OrderByDescending(x => x.Date).ThenBy(x => x.Currency).Take(200).ToListAsync(ct);
    }

    public async Task SaveRateAsync(string currency, DateOnly date, decimal rate, CancellationToken ct = default)
    {
        me.RequireAny(Permissions.Setup, Permissions.FinanceManage);
        var cur = (currency ?? "").Trim().ToUpperInvariant();
        new Guard().Require(System.Text.RegularExpressions.Regex.IsMatch(cur, "^[A-Z]{3}$") && cur != "VND", "Currency", "Mã ngoại tệ gồm 3 chữ cái (USD, CNY, EUR...).")
            .Require(rate > 0, "Rate", "Tỷ giá phải lớn hơn 0.").ThrowIfInvalid();
        await using var db = dbf.Create();
        var e = await db.Set<ExchangeRate>().FirstOrDefaultAsync(x => x.Currency == cur && x.Date == date, ct);
        if (e is null) { e = new ExchangeRate { Currency = cur, Date = date }; db.Set<ExchangeRate>().Add(e); }
        e.Rate = rate;
        await db.SaveChangesAsync(ct);
    }

    /// <summary>Tỷ giá gần nhất không sau ngày yêu cầu. VND = 1.</summary>
    public static async Task<decimal> RateAsync(IAppDb db, string currency, DateOnly date, CancellationToken ct = default)
    {
        if (currency == "VND") return 1;
        var r = await db.Set<ExchangeRate>().AsNoTracking().Where(x => x.Currency == currency && x.Date <= date).OrderByDescending(x => x.Date).Select(x => (decimal?)x.Rate).FirstOrDefaultAsync(ct);
        return r ?? throw new ValidationException($"Chưa có tỷ giá {currency} cho ngày {date:dd/MM/yyyy}. Nhập ở Thiết lập › Tỷ giá.");
    }

    public async Task<Dictionary<string, decimal>> CurrentRatesAsync(CancellationToken ct = default)
    {
        me.RequireUserId();
        await using var db = dbf.Create();
        var all = await db.Set<ExchangeRate>().AsNoTracking().OrderByDescending(x => x.Date).Take(300).ToListAsync(ct);
        var d = all.GroupBy(x => x.Currency).ToDictionary(g => g.Key, g => g.First().Rate);
        d["VND"] = 1;
        return d;
    }
}

public sealed class CompanyProfile
{
    public string Name { get; set; } = "Công ty Logistics";
    public string? TaxCode { get; set; }
    public string? Address { get; set; }
    public string? Hotline { get; set; }
    public string? Email { get; set; }
    public string? BankBin { get; set; }
    public string? BankName { get; set; }
    public string? BankAccountNo { get; set; }
    public string? BankAccountName { get; set; }
}

public sealed class CompanyService(IAppDbFactory dbf, ICurrentUser me)
{
    public async Task<CompanyProfile> GetAsync(CancellationToken ct = default)
    {
        await using var db = dbf.Create();
        return await LoadAsync(db, ct);
    }

    public static async Task<CompanyProfile> LoadAsync(IAppDb db, CancellationToken ct = default)
    {
        var v = await db.Set<SystemSetting>().AsNoTracking().Where(x => x.Key == "company").Select(x => x.Value).FirstOrDefaultAsync(ct);
        return v is null ? new CompanyProfile() : JsonSerializer.Deserialize<CompanyProfile>(v) ?? new CompanyProfile();
    }

    public async Task SaveAsync(CompanyProfile m, CancellationToken ct = default)
    {
        me.Require(Permissions.Setup);
        new Guard().NotEmpty(m.Name, "Name", "Tên công ty")
            .Require(string.IsNullOrEmpty(m.BankBin) || System.Text.RegularExpressions.Regex.IsMatch(m.BankBin, @"^\d{6}$"), "BankBin", "BIN ngân hàng gồm 6 chữ số.")
            .Require(string.IsNullOrEmpty(m.BankAccountNo) || System.Text.RegularExpressions.Regex.IsMatch(m.BankAccountNo, @"^[0-9A-Za-z]{5,19}$"), "BankAccountNo", "Số tài khoản 5–19 ký tự.").ThrowIfInvalid();
        await using var db = dbf.Create();
        var e = await db.Set<SystemSetting>().FirstOrDefaultAsync(x => x.Key == "company", ct);
        if (e is null) { e = new SystemSetting { Key = "company" }; db.Set<SystemSetting>().Add(e); }
        e.Value = JsonSerializer.Serialize(m);
        await db.SaveChangesAsync(ct);
    }
}
