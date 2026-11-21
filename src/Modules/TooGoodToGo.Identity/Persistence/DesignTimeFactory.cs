using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace TooGoodToGo.Identity.Persistence;

// Used only by `dotnet ef` tooling.
public class DesignTimeFactory : IDesignTimeDbContextFactory<IdentityDbContext>
{
    public IdentityDbContext CreateDbContext(string[] args)
    {
        var o = new DbContextOptionsBuilder<IdentityDbContext>()
            .UseNpgsql("Host=localhost;Port=5433;Database=toogoodtogo;Username=postgres;Password=postgres",
                n => n.MigrationsHistoryTable("__ef_migrations", IdentityDbContext.Schema))
            .Options;
        return new IdentityDbContext(o);
    }
}
