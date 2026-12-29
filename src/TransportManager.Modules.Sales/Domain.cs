using TransportManager.Modules.Core.Domain;
using TransportManager.SharedKernel;
using Microsoft.EntityFrameworkCore;

namespace TransportManager.Modules.Sales;

/// <summary>Phương thức vận chuyển. Ftl, Ltl là trong nước; từ SeaFcl trở đi là quốc tế.</summary>
public enum TransportMode { Ftl = 0, Ltl = 1, SeaFcl = 2, SeaLcl = 3, Air = 4, CrossBorder = 5, Express = 6 }
public enum TradeDirection { Domestic = 0, Export = 1, Import = 2 }
public enum OrderStatus { Requested = 0, Confirmed = 1, Planned = 2, InTransit = 3, Delivered = 4, Completed = 5, Cancelled = 6 }

public enum MilestoneCode
{
    Created = 0, Confirmed = 1, VehicleAssigned = 2, PickedUp = 3, AtWarehouse = 4, CustomsDeclared = 5, CustomsCleared = 6,
    Departed = 7, Transshipment = 8, Arrived = 9, OutForDelivery = 10, Delivered = 11, Exception = 12, Note = 13, Cancelled = 14, Completed = 15
}

public class TransportOrder : Entity
{
    public string Code { get; set; } = "";
    /// <summary>Mã tra cứu công khai (ngẫu nhiên, không đoán được từ số đơn).</summary>
    public string TrackingCode { get; set; } = "";
    public Guid CustomerId { get; set; }
    public Partner? Customer { get; set; }
    public string? CustomerRef { get; set; }              // số PO của khách
    public TransportMode Mode { get; set; }
    public TradeDirection Direction { get; set; }
    public OrderStatus Status { get; set; }

    public Guid? OriginId { get; set; }
    public Location? Origin { get; set; }
    public string PickupAddress { get; set; } = "";
    public string? PickupContact { get; set; }
    public string? PickupPhone { get; set; }
    public DateTime? PickupAt { get; set; }
    public Guid? DestinationId { get; set; }
    public Location? Destination { get; set; }
    public string DeliveryAddress { get; set; } = "";
    public string? ConsigneeName { get; set; }
    public string? ConsigneePhone { get; set; }
    public DateTime? DeliveryDue { get; set; }
    public DateTime? DeliveredAt { get; set; }

    public string? Incoterm { get; set; }
    public Guid? CargoTypeId { get; set; }
    public string CargoDescription { get; set; } = "";
    public string? HsCode { get; set; }
    public int Packages { get; set; }
    public decimal GrossKg { get; set; }
    public decimal Cbm { get; set; }
    public decimal ChargeableQty { get; set; }
    public int Containers { get; set; }                   // FCL: số container
    public string? ContainerType { get; set; }
    public decimal CargoValue { get; set; }               // VND, để mua bảo hiểm / khai giá
    public bool IsDangerous { get; set; }
    public string? UnNumber { get; set; }
    public string? Temperature { get; set; }              // yêu cầu nhiệt độ, VD 2–8°C

    public Guid? SalesUserId { get; set; }
    public Guid? QuotationId { get; set; }
    public string? Note { get; set; }
    public string? CancelReason { get; set; }
    public bool FromCustomerApp { get; set; }
    public List<CargoLine> Lines { get; set; } = [];

    public bool IsOpen => Status is OrderStatus.Confirmed or OrderStatus.Planned or OrderStatus.InTransit;
}

/// <summary>Kiện hàng: kích thước cho một kiện (cm), GrossKg là tổng của dòng.</summary>
public class CargoLine : Entity
{
    public Guid OrderId { get; set; }
    public string Description { get; set; } = "";
    public string? PackageType { get; set; }
    public int Packages { get; set; } = 1;
    public decimal LengthCm { get; set; }
    public decimal WidthCm { get; set; }
    public decimal HeightCm { get; set; }
    public decimal GrossKg { get; set; }
    public decimal Cbm => Math.Round(LengthCm * WidthCm * HeightCm * Packages / 1_000_000m, 3);
}

[NotAudited]
public class OrderMilestone : Entity
{
    public Guid OrderId { get; set; }
    public MilestoneCode Code { get; set; }
    public DateTime At { get; set; }
    public string? Place { get; set; }
    public string? Note { get; set; }
    /// <summary>Hiện cho khách hàng và trang tra cứu công khai.</summary>
    public bool IsPublic { get; set; } = true;
}

public enum RateSide { Sell = 0, Buy = 1 }
public enum RateBasis { PerTrip = 0, PerKg = 1, PerCbm = 2, PerContainer = 3, PerShipment = 4, PerRevenueTon = 5 }

/// <summary>Bảng giá theo tuyến (vùng → vùng) và phương thức. Có thể riêng cho một khách / nhà cung cấp.</summary>
public class RateCard : Entity
{
    public RateSide Side { get; set; }
    public Guid? PartnerId { get; set; }
    public Partner? Partner { get; set; }
    public TransportMode Mode { get; set; }
    public string OriginZone { get; set; } = "";
    public string DestinationZone { get; set; } = "";
    public string? EquipmentType { get; set; }            // loại xe hoặc loại container
    public Guid? ChargeCodeId { get; set; }
    public RateBasis Basis { get; set; }
    /// <summary>Bậc số lượng: áp dụng khi số lượng tính cước ≥ FromQty.</summary>
    public decimal FromQty { get; set; }
    public decimal Price { get; set; }
    public decimal MinCharge { get; set; }
    public string Currency { get; set; } = "VND";
    public DateOnly ValidFrom { get; set; }
    public DateOnly? ValidTo { get; set; }
    public string? Note { get; set; }
}

public enum QuoteStatus { Draft = 0, Sent = 1, Accepted = 2, Rejected = 3, Expired = 4 }

public class Quotation : Entity
{
    public string Code { get; set; } = "";
    public Guid CustomerId { get; set; }
    public Partner? Customer { get; set; }
    public TransportMode Mode { get; set; }
    public TradeDirection Direction { get; set; }
    public Guid? OriginId { get; set; }
    public Location? Origin { get; set; }
    public Guid? DestinationId { get; set; }
    public Location? Destination { get; set; }
    public string? Incoterm { get; set; }
    public string CargoDescription { get; set; } = "";
    public int Packages { get; set; }
    public decimal GrossKg { get; set; }
    public decimal Cbm { get; set; }
    public int Containers { get; set; }
    public string? ContainerType { get; set; }
    public decimal ChargeableQty { get; set; }
    public DateOnly ValidUntil { get; set; }
    public int? TransitDays { get; set; }
    public QuoteStatus Status { get; set; }
    public string? Terms { get; set; }
    public string? RejectReason { get; set; }
    public decimal TotalVnd { get; set; }
    public Guid? OrderId { get; set; }
    public Guid? SalesUserId { get; set; }
    public List<QuotationLine> Lines { get; set; } = [];
}

public class QuotationLine : Entity
{
    public Guid QuotationId { get; set; }
    public Guid? ChargeCodeId { get; set; }
    public string Description { get; set; } = "";
    public decimal Quantity { get; set; } = 1;
    public string Unit { get; set; } = "";
    public decimal UnitPrice { get; set; }
    public string Currency { get; set; } = "VND";
    public decimal ExchangeRate { get; set; } = 1;
    public decimal VatRate { get; set; }                  // %
    public int SortOrder { get; set; }
    public decimal AmountVnd => Money.Round(Quantity * UnitPrice * ExchangeRate);
    public decimal VatVnd => Money.Round(AmountVnd * VatRate / 100);
}

public enum ChargeSide { Revenue = 0, Cost = 1 }

/// <summary>Dòng doanh thu / chi phí của đơn hàng, lô quốc tế hoặc chuyến xe. Tỷ giá chốt tại ngày phát sinh.</summary>
public class Charge : Entity
{
    public ChargeSide Side { get; set; }
    public Guid? OrderId { get; set; }
    public TransportOrder? Order { get; set; }
    /// <summary>Chi phí chung của lô quốc tế, phân bổ cho các đơn trong lô.</summary>
    public Guid? ShipmentId { get; set; }
    /// <summary>Chi phí chung của chuyến xe (cước thuê xe ngoài), phân bổ cho các đơn trên chuyến.</summary>
    public Guid? TripId { get; set; }
    public Guid PartnerId { get; set; }
    public Partner? Partner { get; set; }
    public Guid? ChargeCodeId { get; set; }
    public string Description { get; set; } = "";
    public DateOnly Date { get; set; }
    public decimal Quantity { get; set; } = 1;
    public decimal UnitPrice { get; set; }
    public string Currency { get; set; } = "VND";
    public decimal ExchangeRate { get; set; } = 1;
    public decimal VatRate { get; set; }
    public decimal AmountVnd { get; set; }                // chưa VAT
    public decimal VatVnd { get; set; }
    public Guid? StatementId { get; set; }                // đã vào bảng kê công nợ

    public void Recalculate()
    {
        AmountVnd = Money.Round(Quantity * UnitPrice * ExchangeRate);
        VatVnd = Money.Round(AmountVnd * VatRate / 100);
    }
}

public static class Money
{
    public static decimal Round(decimal v) => Math.Round(v, 0, MidpointRounding.AwayFromZero);
}

/// <summary>Tính số lượng tính cước theo thông lệ từng phương thức.</summary>
public static class Chargeable
{
    /// <summary>Hàng không: 6.000 cm³ = 1 kg, làm tròn lên 0,5 kg.</summary>
    public const decimal AirDivisor = 6000;
    /// <summary>Chuyển phát nhanh: 5.000 cm³ = 1 kg, làm tròn lên 0,5 kg.</summary>
    public const decimal ExpressDivisor = 5000;
    /// <summary>Đường bộ hàng ghép: 1 m³ quy đổi 333 kg.</summary>
    public const decimal RoadKgPerCbm = 333;

    public static decimal Of(TransportMode mode, decimal grossKg, decimal cbm, int containers) => mode switch
    {
        TransportMode.Air => HalfUp(Math.Max(grossKg, cbm * 1_000_000 / AirDivisor)),
        TransportMode.Express => HalfUp(Math.Max(grossKg, cbm * 1_000_000 / ExpressDivisor)),
        TransportMode.Ltl or TransportMode.CrossBorder => Math.Ceiling(Math.Max(grossKg, cbm * RoadKgPerCbm)),
        TransportMode.SeaLcl => Math.Round(Math.Max(1, Math.Max(grossKg / 1000, cbm)), 3), // tối thiểu 1 tấn cước
        TransportMode.SeaFcl => Math.Max(1, containers),
        _ => 1
    };

    public static string Unit(TransportMode mode) => mode switch
    {
        TransportMode.SeaFcl => "cont", TransportMode.SeaLcl => "RT", TransportMode.Ftl => "chuyến", _ => "kg"
    };

    private static decimal HalfUp(decimal v) => Math.Ceiling(v * 2) / 2;
}

public static class SalesModel
{
    public static void Configure(ModelBuilder mb)
    {
        mb.Entity<TransportOrder>(e =>
        {
            e.ToTable("orders", "sales");
            e.HasIndex(x => x.Code).IsUnique();
            e.HasIndex(x => x.TrackingCode).IsUnique();
            e.HasIndex(x => new { x.CustomerId, x.CreatedAt });
            e.HasIndex(x => new { x.Status, x.Mode });
            e.Property(x => x.Code).HasMaxLength(30); e.Property(x => x.TrackingCode).HasMaxLength(20);
            e.Property(x => x.GrossKg).HasPrecision(14, 2); e.Property(x => x.Cbm).HasPrecision(12, 3); e.Property(x => x.ChargeableQty).HasPrecision(14, 3); e.Property(x => x.CargoValue).HasPrecision(18, 0);
            e.HasOne(x => x.Customer).WithMany().HasForeignKey(x => x.CustomerId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.Origin).WithMany().HasForeignKey(x => x.OriginId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.Destination).WithMany().HasForeignKey(x => x.DestinationId).OnDelete(DeleteBehavior.Restrict);
            e.HasMany(x => x.Lines).WithOne().HasForeignKey(x => x.OrderId).OnDelete(DeleteBehavior.Cascade);
            e.Ignore(x => x.IsOpen);
        });
        mb.Entity<CargoLine>(e =>
        {
            e.ToTable("cargo_lines", "sales");
            e.Property(x => x.LengthCm).HasPrecision(10, 2); e.Property(x => x.WidthCm).HasPrecision(10, 2); e.Property(x => x.HeightCm).HasPrecision(10, 2); e.Property(x => x.GrossKg).HasPrecision(14, 2);
            e.Ignore(x => x.Cbm);
        });
        mb.Entity<OrderMilestone>(e =>
        {
            e.ToTable("order_milestones", "sales");
            e.HasIndex(x => new { x.OrderId, x.At });
            e.HasOne<TransportOrder>().WithMany().HasForeignKey(x => x.OrderId).OnDelete(DeleteBehavior.Cascade);
        });
        mb.Entity<RateCard>(e =>
        {
            e.ToTable("rate_cards", "sales");
            e.HasIndex(x => new { x.Side, x.Mode, x.OriginZone, x.DestinationZone });
            e.Property(x => x.Price).HasPrecision(16, 2); e.Property(x => x.MinCharge).HasPrecision(16, 2); e.Property(x => x.FromQty).HasPrecision(12, 3); e.Property(x => x.Currency).HasMaxLength(3);
            e.HasOne(x => x.Partner).WithMany().HasForeignKey(x => x.PartnerId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<CatalogItem>().WithMany().HasForeignKey(x => x.ChargeCodeId).OnDelete(DeleteBehavior.SetNull);
        });
        mb.Entity<Quotation>(e =>
        {
            e.ToTable("quotations", "sales");
            e.HasIndex(x => x.Code).IsUnique();
            e.HasIndex(x => new { x.CustomerId, x.Status });
            e.Property(x => x.GrossKg).HasPrecision(14, 2); e.Property(x => x.Cbm).HasPrecision(12, 3); e.Property(x => x.ChargeableQty).HasPrecision(14, 3); e.Property(x => x.TotalVnd).HasPrecision(18, 0);
            e.HasOne(x => x.Customer).WithMany().HasForeignKey(x => x.CustomerId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.Origin).WithMany().HasForeignKey(x => x.OriginId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.Destination).WithMany().HasForeignKey(x => x.DestinationId).OnDelete(DeleteBehavior.Restrict);
            e.HasMany(x => x.Lines).WithOne().HasForeignKey(x => x.QuotationId).OnDelete(DeleteBehavior.Cascade);
        });
        mb.Entity<QuotationLine>(e =>
        {
            e.ToTable("quotation_lines", "sales");
            e.Property(x => x.Quantity).HasPrecision(14, 3); e.Property(x => x.UnitPrice).HasPrecision(16, 2); e.Property(x => x.ExchangeRate).HasPrecision(14, 4); e.Property(x => x.VatRate).HasPrecision(5, 2);
            e.Ignore(x => x.AmountVnd); e.Ignore(x => x.VatVnd);
        });
        mb.Entity<Charge>(e =>
        {
            e.ToTable("charges", "finance");
            e.HasIndex(x => x.OrderId); e.HasIndex(x => x.ShipmentId); e.HasIndex(x => x.TripId);
            e.HasIndex(x => new { x.PartnerId, x.Side, x.StatementId });
            e.Property(x => x.Quantity).HasPrecision(14, 3); e.Property(x => x.UnitPrice).HasPrecision(16, 2); e.Property(x => x.ExchangeRate).HasPrecision(14, 4); e.Property(x => x.VatRate).HasPrecision(5, 2);
            e.Property(x => x.AmountVnd).HasPrecision(18, 0); e.Property(x => x.VatVnd).HasPrecision(18, 0); e.Property(x => x.Currency).HasMaxLength(3);
            e.HasOne(x => x.Order).WithMany().HasForeignKey(x => x.OrderId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.Partner).WithMany().HasForeignKey(x => x.PartnerId).OnDelete(DeleteBehavior.Restrict);
        });
    }
}

/// <summary>
/// Phạm vi dữ liệu kinh doanh: đơn, báo giá thuộc phạm vi khi người phụ trách đơn / báo giá hoặc người phụ trách khách hàng nằm trong danh sách.
/// owners null: toàn công ty.
/// </summary>
public static class SalesScope
{
    public static IQueryable<TransportOrder> Orders(IQueryable<TransportOrder> q, List<Guid?>? owners) =>
        owners is null ? q : q.Where(o => owners.Contains(o.SalesUserId) || owners.Contains(o.Customer!.SalesUserId));

    public static IQueryable<Quotation> Quotes(IQueryable<Quotation> q, List<Guid?>? owners) =>
        owners is null ? q : q.Where(x => owners.Contains(x.SalesUserId) || owners.Contains(x.Customer!.SalesUserId));
}
