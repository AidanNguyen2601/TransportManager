using TransportManager.Modules.Core.Domain;
using TransportManager.Modules.Sales;
using TransportManager.SharedKernel;
using Microsoft.EntityFrameworkCore;

namespace TransportManager.Modules.Forwarding;

public enum ShipmentStatus { Booked = 0, Departed = 1, Arrived = 2, Closed = 3, Cancelled = 4 }
public enum FreightTerm { Prepaid = 0, Collect = 1 }

/// <summary>Lô quốc tế: một booking / vận đơn chủ (MBL, MAWB, mã vận đơn hãng) gom một hoặc nhiều đơn hàng.</summary>
public class Shipment : Entity
{
    public string Code { get; set; } = "";
    public TransportMode Mode { get; set; }
    public TradeDirection Direction { get; set; }
    public Guid? CarrierId { get; set; }
    public Partner? Carrier { get; set; }
    public Guid? AgentId { get; set; }                     // đại lý đầu nước ngoài
    public Partner? Agent { get; set; }
    public string? BookingNo { get; set; }
    public string? MasterNo { get; set; }
    public string? VesselFlight { get; set; }              // tên tàu / số hiệu chuyến bay / biển số xe
    public string? Voyage { get; set; }
    public Guid? OriginPortId { get; set; }
    public Location? OriginPort { get; set; }
    public Guid? DestPortId { get; set; }
    public Location? DestPort { get; set; }
    public DateTime? Etd { get; set; }
    public DateTime? Eta { get; set; }
    public DateTime? Atd { get; set; }
    public DateTime? Ata { get; set; }
    public DateTime? CutOff { get; set; }                  // hạn hạ bãi / cắt máng
    public DateTime? DocCutOff { get; set; }               // hạn nộp SI, VGM
    public ShipmentStatus Status { get; set; }
    public string? Note { get; set; }
    public List<ShipmentOrder> Orders { get; set; } = [];
    public List<ShipContainer> Containers { get; set; } = [];
}

public class ShipmentOrder : Entity
{
    public Guid ShipmentId { get; set; }
    public Shipment? Shipment { get; set; }
    public Guid OrderId { get; set; }
    public TransportOrder? Order { get; set; }
    public string? HouseNo { get; set; }                   // HBL / HAWB
    public FreightTerm Freight { get; set; }
}

public class ShipContainer : Entity
{
    public Guid ShipmentId { get; set; }
    public string Number { get; set; } = "";
    public string Type { get; set; } = "40HC";
    public string? SealNo { get; set; }
    public decimal? VgmKg { get; set; }
    /// <summary>Số ngày miễn phí lưu bãi (DEM), tính từ ngày tàu đến.</summary>
    public int FreeDemDays { get; set; } = 7;
    /// <summary>Số ngày miễn phí giữ vỏ (DET), tính từ ngày kéo khỏi cảng.</summary>
    public int FreeDetDays { get; set; } = 7;
    public DateOnly? GateOut { get; set; }                 // kéo khỏi cảng
    public DateOnly? EmptyReturn { get; set; }             // trả vỏ
}

public enum DocStatus { Missing = 0, Received = 1, Approved = 2 }

public class ShipmentDocument : Entity
{
    public Guid ShipmentId { get; set; }
    public Shipment? Shipment { get; set; }
    public string Name { get; set; } = "";
    public string? DocNo { get; set; }
    public DocStatus Status { get; set; }
    public bool Required { get; set; } = true;
    /// <summary>Cho khách của lô tải về.</summary>
    public bool Shared { get; set; }
    public int SortOrder { get; set; }
}

public enum CustomsChannel { Pending = 0, Green = 1, Yellow = 2, Red = 3 }
public enum CustomsStatus { Declared = 0, Cleared = 1, Cancelled = 2 }

public class CustomsDeclaration : Entity
{
    public Guid ShipmentId { get; set; }
    public Shipment? Shipment { get; set; }
    public Guid OrderId { get; set; }
    public TransportOrder? Order { get; set; }
    public string Number { get; set; } = "";
    public string? TypeCode { get; set; }                  // A11, B11...
    public string? CustomsOffice { get; set; }
    public DateTime DeclaredAt { get; set; }
    public CustomsChannel Channel { get; set; }
    public CustomsStatus Status { get; set; }
    public DateTime? ClearedAt { get; set; }
    public decimal ImportDuty { get; set; }
    public decimal VatAmount { get; set; }
}

public static class ShippingNumbers
{
    /// <summary>Số container ISO 6346: 4 chữ + 6 số + 1 số kiểm tra.</summary>
    public static bool IsContainer(string? s)
    {
        if (s is null || !System.Text.RegularExpressions.Regex.IsMatch(s, "^[A-Z]{3}[UJZ][0-9]{7}$")) return false;
        var sum = 0;
        for (var i = 0; i < 10; i++)
        {
            int v;
            if (char.IsDigit(s[i])) v = s[i] - '0';
            else { v = 10 + (s[i] - 'A'); v += (v - 1) / 10; } // bỏ qua 11, 22, 33
            sum += v << i;
        }
        return sum % 11 % 10 == s[10] - '0';
    }

    /// <summary>MAWB: 3 số mã hãng + 8 số, số cuối = 7 số trước chia 7 lấy dư.</summary>
    public static bool IsAwb(string? s)
    {
        var d = (s ?? "").Replace("-", "").Replace(" ", "");
        return d.Length == 11 && d.All(char.IsAsciiDigit) && int.Parse(d.Substring(3, 7)) % 7 == d[10] - '0';
    }

    public static string FormatAwb(string s) { var d = s.Replace("-", "").Replace(" ", ""); return $"{d[..3]}-{d[3..]}"; }
    public static bool IsDeclaration(string? s) => s is { Length: 12 } && s.All(char.IsAsciiDigit);
}

public static class ForwardingModel
{
    public static void Configure(ModelBuilder mb)
    {
        mb.Entity<Shipment>(e =>
        {
            e.ToTable("shipments", "forwarding"); e.HasIndex(x => x.Code).IsUnique(); e.HasIndex(x => new { x.Status, x.Etd }); e.HasIndex(x => x.MasterNo);
            e.HasOne(x => x.Carrier).WithMany().HasForeignKey(x => x.CarrierId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.Agent).WithMany().HasForeignKey(x => x.AgentId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.OriginPort).WithMany().HasForeignKey(x => x.OriginPortId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.DestPort).WithMany().HasForeignKey(x => x.DestPortId).OnDelete(DeleteBehavior.Restrict);
            e.HasMany(x => x.Orders).WithOne(x => x.Shipment).HasForeignKey(x => x.ShipmentId).OnDelete(DeleteBehavior.Cascade);
            e.HasMany(x => x.Containers).WithOne().HasForeignKey(x => x.ShipmentId).OnDelete(DeleteBehavior.Cascade);
        });
        mb.Entity<ShipmentOrder>(e =>
        {
            e.ToTable("shipment_orders", "forwarding"); e.HasIndex(x => new { x.ShipmentId, x.OrderId }).IsUnique(); e.HasIndex(x => x.OrderId);
            e.HasOne(x => x.Order).WithMany().HasForeignKey(x => x.OrderId).OnDelete(DeleteBehavior.Restrict);
        });
        mb.Entity<ShipContainer>(e => { e.ToTable("containers", "forwarding"); e.HasIndex(x => new { x.ShipmentId, x.Number }).IsUnique(); e.Property(x => x.Number).HasMaxLength(11); e.Property(x => x.VgmKg).HasPrecision(10, 1); });
        mb.Entity<ShipmentDocument>(e => { e.ToTable("documents", "forwarding"); e.HasOne(x => x.Shipment).WithMany().HasForeignKey(x => x.ShipmentId).OnDelete(DeleteBehavior.Cascade); });
        mb.Entity<CustomsDeclaration>(e =>
        {
            e.ToTable("customs_declarations", "forwarding"); e.HasIndex(x => x.Number).IsUnique(); e.Property(x => x.Number).HasMaxLength(12); e.Property(x => x.ImportDuty).HasPrecision(18, 0); e.Property(x => x.VatAmount).HasPrecision(18, 0);
            e.HasOne(x => x.Shipment).WithMany().HasForeignKey(x => x.ShipmentId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Order).WithMany().HasForeignKey(x => x.OrderId).OnDelete(DeleteBehavior.Restrict);
        });
        mb.Entity<Charge>().HasOne<Shipment>().WithMany().HasForeignKey(x => x.ShipmentId).OnDelete(DeleteBehavior.Restrict);
    }
}
