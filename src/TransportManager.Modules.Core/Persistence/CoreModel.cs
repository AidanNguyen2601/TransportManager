using TransportManager.Modules.Core.Domain;
using Microsoft.EntityFrameworkCore;

namespace TransportManager.Modules.Core.Persistence;

public static class CoreModel
{
    public static void Configure(ModelBuilder mb)
    {
        mb.Entity<AppUser>(e =>
        {
            e.ToTable("users", "core");
            e.HasIndex(x => x.UserName).IsUnique();
            e.HasIndex(x => x.Email);
            e.Property(x => x.UserName).HasMaxLength(100);
            e.Property(x => x.FullName).HasMaxLength(200);
            e.Property(x => x.Email).HasMaxLength(200);
            e.Property(x => x.Phone).HasMaxLength(30);
            e.Property(x => x.EmployeeCode).HasMaxLength(30);
            e.HasOne(x => x.Department).WithMany().HasForeignKey(x => x.DepartmentId).OnDelete(DeleteBehavior.SetNull);
            e.HasOne(x => x.Position).WithMany().HasForeignKey(x => x.PositionId).OnDelete(DeleteBehavior.SetNull);
            e.HasMany(x => x.Roles).WithOne().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(x => x.PartnerId);
            e.HasIndex(x => x.DriverId);
            e.HasOne<Partner>().WithMany().HasForeignKey(x => x.PartnerId).OnDelete(DeleteBehavior.Restrict);
        });
        mb.Entity<AppRole>(e =>
        {
            e.ToTable("roles", "core");
            e.HasIndex(x => x.Code).IsUnique();
            e.Property(x => x.Code).HasMaxLength(50);
            e.Property(x => x.Name).HasMaxLength(150);
        });
        mb.Entity<UserRole>(e =>
        {
            e.ToTable("user_roles", "core");
            e.HasKey(x => new { x.UserId, x.RoleId });
            e.HasOne(x => x.Role).WithMany().HasForeignKey(x => x.RoleId).OnDelete(DeleteBehavior.Cascade);
        });
        mb.Entity<Notification>(e =>
        {
            e.ToTable("notifications", "core");
            e.HasIndex(x => new { x.UserId, x.ReadAt, x.CreatedAt });
            e.HasIndex(x => new { x.UserId, x.DedupKey }).IsUnique().HasFilter("dedup_key IS NOT NULL");
            e.Property(x => x.Title).HasMaxLength(300);
            e.Property(x => x.Link).HasMaxLength(500);
            e.Property(x => x.Module).HasMaxLength(50);
            e.Property(x => x.DedupKey).HasMaxLength(200);
        });
        mb.Entity<Attachment>(e =>
        {
            e.ToTable("attachments", "core");
            e.HasIndex(x => new { x.OwnerType, x.OwnerId });
            e.Property(x => x.OwnerType).HasMaxLength(50);
            e.Property(x => x.FileName).HasMaxLength(300);
            e.Property(x => x.ContentType).HasMaxLength(150);
            e.Property(x => x.StorageKey).HasMaxLength(500);
            e.Property(x => x.Category).HasMaxLength(30);
        });
        mb.Entity<AuditEntry>(e =>
        {
            e.ToTable("audit_log", "core");
            e.HasIndex(x => x.At);
            e.HasIndex(x => new { x.EntityType, x.EntityId });
            e.Property(x => x.Changes).HasColumnType("jsonb");
            e.Property(x => x.IpAddress).HasMaxLength(64);
            e.Property(x => x.Action).HasMaxLength(30);
            e.HasIndex(x => new { x.UserId, x.At });
        });
        mb.Entity<CustomReport>(e =>
        {
            e.ToTable("custom_reports", "core");
            e.Property(x => x.Name).HasMaxLength(200);
            e.Property(x => x.Group).HasMaxLength(100);
            e.Property(x => x.ParamsJson).HasColumnType("jsonb");
        });
        mb.Entity<UserPreference>(e =>
        {
            e.ToTable("user_preferences", "core");
            e.HasKey(x => new { x.UserId, x.Key });
            e.Property(x => x.Key).HasMaxLength(100);
            e.Property(x => x.Value).HasColumnType("jsonb");
            e.HasOne<AppUser>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        });
        mb.Entity<SystemSetting>(e =>
        {
            e.ToTable("settings", "core");
            e.HasKey(x => x.Key);
        });

        // -------- Danh mục --------
        mb.Entity<Department>(e =>
        {
            e.ToTable("departments", "catalog");
            e.HasIndex(x => x.Code).IsUnique();
            e.Property(x => x.Code).HasMaxLength(30);
            e.Property(x => x.Name).HasMaxLength(200);
            e.HasOne(x => x.Parent).WithMany().HasForeignKey(x => x.ParentId).OnDelete(DeleteBehavior.Restrict);
        });
        mb.Entity<Position>(e =>
        {
            e.ToTable("positions", "catalog");
            e.HasIndex(x => x.Code).IsUnique();
            e.Property(x => x.Code).HasMaxLength(30);
            e.Property(x => x.Name).HasMaxLength(150);
        });
        mb.Entity<CatalogItem>(e =>
        {
            e.ToTable("items", "catalog");
            e.HasIndex(x => new { x.Category, x.Code }).IsUnique();
            e.Property(x => x.Code).HasMaxLength(50);
            e.Property(x => x.Name).HasMaxLength(250);
        });
        mb.Entity<Partner>(e =>
        {
            e.ToTable("partners", "catalog");
            e.HasIndex(x => x.Code).IsUnique();
            e.HasIndex(x => x.TaxCode);
            e.Property(x => x.Code).HasMaxLength(30);
            e.Property(x => x.Name).HasMaxLength(300);
            e.Property(x => x.TaxCode).HasMaxLength(20);
            e.Property(x => x.CountryCode).HasMaxLength(2);
            e.Property(x => x.CreditLimit).HasPrecision(16, 0);
        });
        mb.Entity<Location>(e =>
        {
            e.ToTable("locations", "catalog");
            e.HasIndex(x => x.Code).IsUnique();
            e.HasIndex(x => x.Zone);
            e.Property(x => x.Code).HasMaxLength(30);
            e.Property(x => x.Name).HasMaxLength(250);
            e.Property(x => x.CountryCode).HasMaxLength(2);
            e.Property(x => x.Zone).HasMaxLength(20);
        });
        mb.Entity<ExchangeRate>(e =>
        {
            e.ToTable("exchange_rates", "catalog");
            e.HasIndex(x => new { x.Currency, x.Date }).IsUnique();
            e.Property(x => x.Currency).HasMaxLength(3);
            e.Property(x => x.Rate).HasPrecision(14, 4);
        });
        mb.Entity<NumberSequence>(e =>
        {
            e.ToTable("number_sequences", "core");
            e.HasKey(x => x.Key);
            e.Property(x => x.Key).HasMaxLength(60);
        });
    }
}
