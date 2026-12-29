using TransportManager.Modules.Finance;
using TransportManager.Modules.Fleet;
using TransportManager.Modules.Forwarding;
using TransportManager.Modules.Sales;

namespace TransportManager.Tests;

public class UnitTests
{
    [Theory]
    [InlineData(TransportMode.Air, 100, 1.0, 167)]        // 1 m³ = 166,67 kg → 167
    [InlineData(TransportMode.Air, 200, 1.0, 200)]        // kg thực lớn hơn
    [InlineData(TransportMode.Air, 85, 0.7, 117)]         // 116,67 → 117
    [InlineData(TransportMode.Express, 14, 0.12, 24)]     // 120.000 / 5000
    [InlineData(TransportMode.Express, 2.1, 0.0, 2.5)]    // làm tròn lên 0,5
    [InlineData(TransportMode.Ltl, 300, 2.0, 666)]        // 2 m³ × 333
    [InlineData(TransportMode.CrossBorder, 6400, 10.0, 6400)]
    [InlineData(TransportMode.SeaLcl, 1250, 4.6, 4.6)]    // m³ lớn hơn tấn
    [InlineData(TransportMode.SeaLcl, 200, 0.3, 1)]       // tối thiểu 1 RT
    [InlineData(TransportMode.Ftl, 9000, 30.0, 1)]
    public void Khoi_luong_tinh_cuoc(TransportMode mode, double kg, double cbm, double expected) => Assert.Equal(Math.Round((decimal)expected, 3), Chargeable.Of(mode, (decimal)kg, (decimal)cbm, 0));

    [Fact]
    public void Fcl_tinh_theo_so_container() => Assert.Equal(3, Chargeable.Of(TransportMode.SeaFcl, 40000, 180, 3));

    [Theory]
    [InlineData("CSQU3054383", true)]    // ví dụ chuẩn trong ISO 6346
    [InlineData("CSQU3054384", false)]
    [InlineData("MSKU1234565", true)]
    [InlineData("CSQX3054383", false)]   // ký tự thứ 4 phải là U, J hoặc Z
    [InlineData("CSQU305438", false)]
    public void So_container_iso6346(string no, bool ok) => Assert.Equal(ok, ShippingNumbers.IsContainer(no));

    [Theory]
    [InlineData("999-12345675", true)]   // 1234567 % 7 = 5
    [InlineData("99912345675", true)]
    [InlineData("999-12345676", false)]
    [InlineData("999-1234567", false)]
    public void So_awb(string no, bool ok) => Assert.Equal(ok, ShippingNumbers.IsAwb(no));

    [Fact]
    public void Gia_ap_dung_muc_toi_thieu_va_bac_so_luong()
    {
        var r = new RateCard { Basis = RateBasis.PerKg, Price = 3_600, MinCharge = 350_000 };
        Assert.Equal((1m, 350_000m, true), RateService.Price(r, TransportMode.Ltl, 50, 0.1m, 0));
        Assert.Equal((500m, 3_600m, false), RateService.Price(r, TransportMode.Ltl, 500, 0.1m, 0));
    }

    [Fact]
    public void Phan_bo_chi_phi_khong_lech_tong()
    {
        var x = Allocation.Split(1_000_000, [1, 1, 1]);
        Assert.Equal(1_000_000, x.Sum());
        Assert.Equal([500m, 500m], Allocation.Split(1000, [0, 0]));     // không có trọng số thì chia đều
        Assert.Equal([750m, 250m], Allocation.Split(1000, [3, 1]));
    }

    [Fact]
    public void Tieu_hao_nhien_lieu_bo_lan_do_dau() => Assert.Equal(20, FleetService.Consumption([(1000, 80), (1500, 100), (2000, 100)]));

    [Fact]
    public void Han_luu_bai_va_giu_vo()
    {
        var s = new Shipment { Direction = TradeDirection.Import, Ata = new DateTime(2026, 12, 1, 3, 0, 0, DateTimeKind.Utc) };
        var c = new ShipContainer { FreeDemDays = 5, FreeDetDays = 7 };
        var v = ShipmentService.View(c, s, new DateOnly(2026, 12, 10));
        Assert.Equal(new DateOnly(2026, 12, 6), v.DemDeadline); Assert.Equal(4, v.DemOver); Assert.Equal(0, v.DetOver);
        c.GateOut = new DateOnly(2026, 12, 5);
        v = ShipmentService.View(c, s, new DateOnly(2026, 12, 20));
        Assert.Equal(0, v.DemOver); Assert.Equal(new DateOnly(2026, 12, 12), v.DetDeadline); Assert.Equal(8, v.DetOver);
    }

    [Fact]
    public void VietQr_dung_crc_va_so_tien()
    {
        Assert.Equal(0x29B1, VietQr.Crc16("123456789"));
        var p = VietQr.Build("970436", "0011002233445", 1_250_000, "VCABCD2345");
        Assert.Contains("54071250000", p); Assert.Contains("VCABCD2345", p);
        Assert.Equal(VietQr.Crc16(p[..^4]).ToString("X4"), p[^4..]);
    }
}
