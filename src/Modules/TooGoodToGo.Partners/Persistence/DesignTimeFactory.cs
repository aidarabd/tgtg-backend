using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using TooGoodToGo.Identity.Persistence;

namespace TooGoodToGo.Partners.Persistence;

// Used only by `dotnet ef` tooling; connects to the API's ConnectionStrings:Default (see DesignTimeConnection).
public class DesignTimeFactory : IDesignTimeDbContextFactory<PartnersDbContext>
{
    public PartnersDbContext CreateDbContext(string[] args)
    {
        var o = new DbContextOptionsBuilder<PartnersDbContext>()
            .UseNpgsql(DesignTimeConnection.Get(),
                n => n.MigrationsHistoryTable("__ef_migrations", PartnersDbContext.Schema))
            .Options;
        return new PartnersDbContext(o);
    }
}
