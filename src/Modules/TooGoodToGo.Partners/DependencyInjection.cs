using Microsoft.AspNetCore.Builder;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using TooGoodToGo.Partners.Application;
using TooGoodToGo.Partners.Persistence;

namespace TooGoodToGo.Partners;

public static class DependencyInjection
{
    /// <summary>Partners, stores and staff. Needs the identity module registered first.</summary>
    public static IServiceCollection AddPartnersModule(this IServiceCollection services, IConfiguration config)
    {
        services.AddDbContext<PartnersDbContext>(o =>
            o.UseNpgsql(config.GetConnectionString("Default"),
                n => n.MigrationsHistoryTable("__ef_migrations", PartnersDbContext.Schema)));

        services.AddHealthChecks().AddDbContextCheck<PartnersDbContext>("partners-db");

        services.AddScoped<PartnerService>();
        services.AddScoped<StoreService>();

        services.AddControllers().AddApplicationPart(typeof(DependencyInjection).Assembly);
        return services;
    }

    public static async Task MigratePartnersAsync(this IApplicationBuilder app)
    {
        using var scope = app.ApplicationServices.CreateScope();
        await scope.ServiceProvider.GetRequiredService<PartnersDbContext>().Database.MigrateAsync();
    }
}
