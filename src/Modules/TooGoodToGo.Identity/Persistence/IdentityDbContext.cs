using Microsoft.EntityFrameworkCore;
using TooGoodToGo.Identity.Domain;

namespace TooGoodToGo.Identity.Persistence;

public class IdentityDbContext(DbContextOptions<IdentityDbContext> options) : DbContext(options)
{
    public const string Schema = "identity";

    public DbSet<User> Users => Set<User>();
    public DbSet<UserRoleAssignment> UserRoles => Set<UserRoleAssignment>();
    public DbSet<OtpCode> OtpCodes => Set<OtpCode>();
    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();
    public DbSet<UserAddress> UserAddresses => Set<UserAddress>();
    public DbSet<AddressLabel> AddressLabels => Set<AddressLabel>();
    public DbSet<DeviceToken> DeviceTokens => Set<DeviceToken>();

    public static readonly Guid HomeLabelId = new("5f0c6a52-0000-4000-8000-000000000001");
    public static readonly Guid WorkLabelId = new("5f0c6a52-0000-4000-8000-000000000002");
    public static readonly Guid OtherLabelId = new("5f0c6a52-0000-4000-8000-000000000003");

    protected override void OnModelCreating(ModelBuilder b)
    {
        b.HasDefaultSchema(Schema);

        b.Entity<User>(e =>
        {
            e.ToTable("users");
            e.HasKey(x => x.Id);
            e.Property(x => x.Phone).HasMaxLength(16).IsRequired();
            e.HasIndex(x => x.Phone).IsUnique();
            e.Property(x => x.FirstName).HasMaxLength(100);
            e.Property(x => x.LastName).HasMaxLength(100);
            e.Property(x => x.Email).HasMaxLength(256);
        });

        b.Entity<UserRoleAssignment>(e =>
        {
            e.ToTable("user_roles");
            e.HasKey(x => new { x.UserId, x.Role });
            e.Property(x => x.Role).HasConversion<string>().HasMaxLength(32);
            e.HasIndex(x => x.Role); // "all couriers", "all sellers" for the admin
            e.HasOne(x => x.User).WithMany(u => u.Roles).HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<OtpCode>(e =>
        {
            e.ToTable("otp_codes");
            e.HasKey(x => x.Id);
            e.Property(x => x.Phone).HasMaxLength(16).IsRequired();
            e.Property(x => x.CodeHash).HasMaxLength(128).IsRequired();
            e.HasIndex(x => new { x.Phone, x.CreatedAt });
        });

        b.Entity<RefreshToken>(e =>
        {
            e.ToTable("refresh_tokens");
            e.HasKey(x => x.Id);
            e.Property(x => x.TokenHash).HasMaxLength(128).IsRequired();
            e.HasIndex(x => x.TokenHash).IsUnique();
            e.Property(x => x.DeviceId).HasMaxLength(128);
            e.Property(x => x.DeviceName).HasMaxLength(128);
            e.HasOne(x => x.User).WithMany(u => u.RefreshTokens).HasForeignKey(x => x.UserId);
        });

        b.Entity<AddressLabel>(e =>
        {
            e.ToTable("address_labels");
            e.HasKey(x => x.Id);
            e.Property(x => x.Code).HasMaxLength(32).IsRequired();
            e.HasIndex(x => x.Code).IsUnique();
            e.Property(x => x.Name).HasMaxLength(64).IsRequired();
            e.HasData(
                new AddressLabel { Id = HomeLabelId, Code = "HOME", Name = "Дом", SortOrder = 1, IsActive = true },
                new AddressLabel { Id = WorkLabelId, Code = "WORK", Name = "Работа", SortOrder = 2, IsActive = true },
                new AddressLabel { Id = OtherLabelId, Code = "OTHER", Name = "Другое", SortOrder = 3, IsActive = true });
        });

        b.Entity<UserAddress>(e =>
        {
            e.ToTable("user_addresses");
            e.HasKey(x => x.Id);
            e.Property(x => x.CustomLabel).HasMaxLength(64);
            e.Property(x => x.AddressLine).HasMaxLength(512).IsRequired();
            e.Property(x => x.Lat).HasPrecision(9, 6);
            e.Property(x => x.Lng).HasPrecision(9, 6);
            e.Property(x => x.EntranceComment).HasMaxLength(512);
            e.HasOne(x => x.User).WithMany(u => u.Addresses).HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Label).WithMany().HasForeignKey(x => x.LabelId).OnDelete(DeleteBehavior.Restrict);
            e.HasIndex(x => x.UserId);
            // at most one default address per user
            e.HasIndex(x => x.UserId).HasDatabaseName("ux_user_addresses_one_default").IsUnique().HasFilter("\"IsDefault\"");
        });

        b.Entity<DeviceToken>(e =>
        {
            e.ToTable("device_tokens");
            e.HasKey(x => x.Id);
            e.Property(x => x.Platform).HasConversion<string>().HasMaxLength(16);
            e.Property(x => x.PushToken).HasMaxLength(512).IsRequired();
            e.HasIndex(x => x.PushToken).IsUnique();
            e.HasOne(x => x.User).WithMany(u => u.DeviceTokens).HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        });
    }
}
