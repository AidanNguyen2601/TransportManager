using TransportManager.Modules.Core.Domain;
using TransportManager.Modules.Sales;
using TransportManager.SharedKernel;
using Microsoft.EntityFrameworkCore;

namespace TransportManager.Modules.Fleet;

public enum VehicleStatus { Active = 0, Maintenance = 1, Inactive = 2 }

public class Vehicle : Entity
{
    public string Plate { get; set; } = "";
    public string Type { get; set; } = "";                 // Xe tải 5T, Đầu kéo...
    public string? Brand { get; set; }
    public int? Year { get; set; }
    public decimal PayloadKg { get; set; }
    public decimal VolumeCbm { get; set; }
    public bool IsReefer { get; set; }
    public VehicleStatus Status { get; set; }
    public int OdometerKm { get; set; }
    public decimal FuelNorm { get; set; }                  // định mức lít/100 km
    public DateOnly? InspectionExpiry { get; set; }        // đăng kiểm
    public DateOnly? InsuranceExpiry { get; set; }
    public DateOnly? BadgeExpiry { get; set; }             // phù hiệu
    public string? Note { get; set; }
}

public enum DriverStatus { Active = 0, OnLeave = 1, Inactive = 2 }

public class Driver : Entity
{
    public string Code { get; set; } = "";
    public string FullName { get; set; } = "";
    public string Phone { get; set; } = "";
    public string? LicenseNo { get; set; }
    public string? LicenseClass { get; set; }
    public DateOnly? LicenseExpiry { get; set; }
    public DateOnly? HealthCheckExpiry { get; set; }
    public Guid? DefaultVehicleId { get; set; }
    public DriverStatus Status { get; set; }
    public string? Note { get; set; }
}

public enum TripStatus { Planned = 0, Assigned = 1, InProgress = 2, Completed = 3, Cancelled = 4 }

/// <summary>Chuyến xe: xe nhà (VehicleId + DriverId) hoặc xe thuê ngoài (CarrierId).</summary>
public class Trip : Entity
{
    public string Code { get; set; } = "";
    public Guid? VehicleId { get; set; }
    public Vehicle? Vehicle { get; set; }
    public Guid? DriverId { get; set; }
    public Driver? Driver { get; set; }
    public Guid? CarrierId { get; set; }
    public Partner? Carrier { get; set; }
    public string? ExternalPlate { get; set; }
    public string? ExternalDriver { get; set; }
    public string? ExternalPhone { get; set; }
    public decimal HireCost { get; set; }                  // cước thuê ngoài, chưa VAT
    public DateTime PlannedStart { get; set; }
    public DateTime PlannedEnd { get; set; }
    public DateTime? StartedAt { get; set; }
    public DateTime? CompletedAt { get; set; }
    public int? StartOdometer { get; set; }
    public int? EndOdometer { get; set; }
    public TripStatus Status { get; set; }
    public double? LastLat { get; set; }
    public double? LastLng { get; set; }
    public DateTime? LastPositionAt { get; set; }
    public string? Note { get; set; }
    public string? CancelReason { get; set; }
    public List<TripStop> Stops { get; set; } = [];
}

public enum StopKind { Pickup = 0, Delivery = 1 }
public enum StopStatus { Pending = 0, Arrived = 1, Done = 2, Failed = 3 }

public class TripStop : Entity
{
    public Guid TripId { get; set; }
    public int Seq { get; set; }
    public Guid OrderId { get; set; }
    public TransportOrder? Order { get; set; }
    public StopKind Kind { get; set; }
    /// <summary>Điểm giao cuối cho người nhận (giao xong thì đơn hoàn thành). Chặng kéo hàng ra cảng không phải điểm cuối.</summary>
    public bool IsFinal { get; set; }
    public string Place { get; set; } = "";
    public string? Contact { get; set; }
    public string? Phone { get; set; }
    public StopStatus Status { get; set; }
    public DateTime? ArrivedAt { get; set; }
    public DateTime? DoneAt { get; set; }
    public string? ReceiverName { get; set; }
    public string? FailReason { get; set; }
    public string? Note { get; set; }
    public double? Lat { get; set; }
    public double? Lng { get; set; }
}

public enum ExpenseStatus { Pending = 0, Approved = 1, Rejected = 2 }

public class DriverExpense : Entity
{
    public Guid TripId { get; set; }
    public Trip? Trip { get; set; }
    public Guid? DriverId { get; set; }
    public Guid? TypeId { get; set; }
    public decimal Amount { get; set; }
    public DateTime At { get; set; }
    public string? Note { get; set; }
    public ExpenseStatus Status { get; set; }
    public Guid? DecidedBy { get; set; }
    public string? RejectReason { get; set; }
}

public class FuelLog : Entity
{
    public Guid VehicleId { get; set; }
    public Vehicle? Vehicle { get; set; }
    public Guid? TripId { get; set; }
    public DateTime At { get; set; }
    public decimal Liters { get; set; }
    public decimal Amount { get; set; }
    public int OdometerKm { get; set; }
    public string? Station { get; set; }
}

public class Maintenance : Entity
{
    public Guid VehicleId { get; set; }
    public Vehicle? Vehicle { get; set; }
    public DateOnly Date { get; set; }
    public string Content { get; set; } = "";
    public string? Garage { get; set; }
    public decimal Cost { get; set; }
    public int? OdometerKm { get; set; }
    public DateOnly? NextDate { get; set; }
    public int? NextKm { get; set; }
}

public static class FleetModel
{
    /// <summary>Chặn trùng lịch xe và tài xế ở mức database (extension btree_gist) — chạy trong migration.</summary>
    public const string ExclusionSql =
        "ALTER TABLE fleet.trips ADD CONSTRAINT ex_trips_vehicle EXCLUDE USING gist (vehicle_id WITH =, tstzrange(planned_start, planned_end, '[)') WITH &&) WHERE (vehicle_id IS NOT NULL AND status IN (0, 1, 2));" +
        "ALTER TABLE fleet.trips ADD CONSTRAINT ex_trips_driver EXCLUDE USING gist (driver_id WITH =, tstzrange(planned_start, planned_end, '[)') WITH &&) WHERE (driver_id IS NOT NULL AND status IN (0, 1, 2));";

    public static void Configure(ModelBuilder mb)
    {
        mb.Entity<Vehicle>(e =>
        {
            e.ToTable("vehicles", "fleet"); e.HasIndex(x => x.Plate).IsUnique(); e.Property(x => x.Plate).HasMaxLength(20);
            e.Property(x => x.PayloadKg).HasPrecision(12, 1); e.Property(x => x.VolumeCbm).HasPrecision(10, 2); e.Property(x => x.FuelNorm).HasPrecision(6, 2);
        });
        mb.Entity<Driver>(e =>
        {
            e.ToTable("drivers", "fleet"); e.HasIndex(x => x.Code).IsUnique(); e.Property(x => x.Code).HasMaxLength(30); e.Property(x => x.FullName).HasMaxLength(200);
            e.HasOne<Vehicle>().WithMany().HasForeignKey(x => x.DefaultVehicleId).OnDelete(DeleteBehavior.SetNull);
        });
        mb.Entity<Trip>(e =>
        {
            e.ToTable("trips", "fleet"); e.HasIndex(x => x.Code).IsUnique(); e.HasIndex(x => new { x.Status, x.PlannedStart }); e.HasIndex(x => x.DriverId);
            e.Property(x => x.HireCost).HasPrecision(16, 0);
            e.HasOne(x => x.Vehicle).WithMany().HasForeignKey(x => x.VehicleId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.Driver).WithMany().HasForeignKey(x => x.DriverId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.Carrier).WithMany().HasForeignKey(x => x.CarrierId).OnDelete(DeleteBehavior.Restrict);
            e.HasMany(x => x.Stops).WithOne().HasForeignKey(x => x.TripId).OnDelete(DeleteBehavior.Cascade);
        });
        mb.Entity<TripStop>(e =>
        {
            e.ToTable("trip_stops", "fleet"); e.HasIndex(x => x.OrderId); e.HasIndex(x => new { x.TripId, x.Seq });
            e.HasOne(x => x.Order).WithMany().HasForeignKey(x => x.OrderId).OnDelete(DeleteBehavior.Restrict);
        });
        mb.Entity<DriverExpense>(e =>
        {
            e.ToTable("driver_expenses", "fleet"); e.HasIndex(x => x.Status); e.Property(x => x.Amount).HasPrecision(14, 0);
            e.HasOne(x => x.Trip).WithMany().HasForeignKey(x => x.TripId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<CatalogItem>().WithMany().HasForeignKey(x => x.TypeId).OnDelete(DeleteBehavior.SetNull);
        });
        mb.Entity<FuelLog>(e =>
        {
            e.ToTable("fuel_logs", "fleet"); e.HasIndex(x => new { x.VehicleId, x.OdometerKm }); e.Property(x => x.Liters).HasPrecision(10, 2); e.Property(x => x.Amount).HasPrecision(14, 0);
            e.HasOne(x => x.Vehicle).WithMany().HasForeignKey(x => x.VehicleId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<Trip>().WithMany().HasForeignKey(x => x.TripId).OnDelete(DeleteBehavior.SetNull);
        });
        mb.Entity<Maintenance>(e =>
        {
            e.ToTable("maintenances", "fleet"); e.HasIndex(x => new { x.VehicleId, x.Date }); e.Property(x => x.Cost).HasPrecision(14, 0);
            e.HasOne(x => x.Vehicle).WithMany().HasForeignKey(x => x.VehicleId).OnDelete(DeleteBehavior.Cascade);
        });
        mb.Entity<Charge>().HasOne<Trip>().WithMany().HasForeignKey(x => x.TripId).OnDelete(DeleteBehavior.Restrict);
    }
}
