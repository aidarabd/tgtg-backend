using Microsoft.EntityFrameworkCore;
using TooGoodToGo.Partners.Domain;

namespace TooGoodToGo.Partners.Persistence;

/// <summary>
/// Tables of the partners module, in their own schema. User ids point to identity.users,
/// but without a foreign key: modules do not reach into each other's tables.
/// </summary>
public class PartnersDbContext(DbContextOptions<PartnersDbContext> options) : DbContext(options)
{
    public const string Schema = "partners";

    public DbSet<Partner> Partners => Set<Partner>();
    public DbSet<Store> Stores => Set<Store>();
    public DbSet<StoreWorkingHours> StoreWorkingHours => Set<StoreWorkingHours>();
    public DbSet<StoreStaff> StoreStaff => Set<StoreStaff>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        b.HasDefaultSchema(Schema);

        b.Entity<Partner>(e =>
        {
            e.ToTable("partners");
            e.HasKey(x => x.Id);
            e.HasIndex(x => x.OwnerUserId).IsUnique();
            e.Property(x => x.LegalName).HasMaxLength(256).IsRequired();
            e.Property(x => x.TaxId).HasMaxLength(64);
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(16);
            e.HasIndex(x => new { x.Status, x.CreatedAt }); // the admin's queue of applications
            e.Property(x => x.StatusReason).HasMaxLength(1000);
        });

        b.Entity<Store>(e =>
        {
            e.ToTable("stores");
            e.HasKey(x => x.Id);
            e.Property(x => x.Name).HasMaxLength(256).IsRequired();
            e.Property(x => x.Description).HasMaxLength(2000);
            e.Property(x => x.Address).HasMaxLength(512).IsRequired();
            e.Property(x => x.City).HasMaxLength(128).IsRequired();
            e.Property(x => x.District).HasMaxLength(128);
            e.Property(x => x.Lat).HasPrecision(9, 6);
            e.Property(x => x.Lng).HasPrecision(9, 6);
            e.Property(x => x.Phone).HasMaxLength(32);
            e.HasIndex(x => new { x.City, x.District });
            e.HasOne(x => x.Partner).WithMany(p => p.Stores).HasForeignKey(x => x.PartnerId).OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<StoreWorkingHours>(e =>
        {
            e.ToTable("store_working_hours", t =>
            {
                t.HasCheckConstraint("ck_store_working_hours_weekday", "\"Weekday\" BETWEEN 1 AND 7");
                t.HasCheckConstraint("ck_store_working_hours_open_before_close", "\"Open\" < \"Close\"");
            });
            e.HasKey(x => x.Id);
            e.HasIndex(x => new { x.StoreId, x.Weekday });
            e.HasOne<Store>().WithMany(s => s.WorkingHours).HasForeignKey(x => x.StoreId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<StoreStaff>(e =>
        {
            e.ToTable("store_staff");
            e.HasKey(x => x.Id);
            e.HasIndex(x => new { x.StoreId, x.UserId }).IsUnique();
            e.HasIndex(x => x.UserId); // "my stores" of an employee
            e.HasOne(x => x.Store).WithMany(s => s.Staff).HasForeignKey(x => x.StoreId).OnDelete(DeleteBehavior.Cascade);
        });
    }
}
