using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace TooGoodToGo.Identity.Persistence;

// Used only by `dotnet ef` tooling; connects to the API's ConnectionStrings:Default (see DesignTimeConnection).
public class DesignTimeFactory : IDesignTimeDbContextFactory<IdentityDbContext>
{
    public IdentityDbContext CreateDbContext(string[] args)
    {
        var o = new DbContextOptionsBuilder<IdentityDbContext>()
            .UseNpgsql(DesignTimeConnection.Get(),
                n => n.MigrationsHistoryTable("__ef_migrations", IdentityDbContext.Schema))
            .Options;
        return new IdentityDbContext(o);
    }
}
