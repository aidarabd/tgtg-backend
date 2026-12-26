using System.Text;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Builder;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using TooGoodToGo.Identity.Auth;
using TooGoodToGo.Identity.Configuration;
using TooGoodToGo.Identity.Persistence;
using TooGoodToGo.Identity.Sms;
using TooGoodToGo.Identity.Users;

namespace TooGoodToGo.Identity;

public static class DependencyInjection
{
    public static IServiceCollection AddIdentityModule(
        this IServiceCollection services, IConfiguration config, IHostEnvironment env)
    {
        services.AddDbContext<IdentityDbContext>(o =>
            o.UseNpgsql(config.GetConnectionString("Default"),
                n => n.MigrationsHistoryTable("__ef_migrations", IdentityDbContext.Schema)));

        services.AddOptions<OtpOptions>().Bind(config.GetSection(OtpOptions.Section))
            .Validate(o => o.Secret.Length >= 16, "Otp:Secret must be at least 16 characters.")
            .ValidateOnStart();
        services.AddOptions<JwtOptions>().Bind(config.GetSection(JwtOptions.Section))
            .Validate(o => o.Secret.Length >= 32, "Jwt:Secret must be at least 32 characters.")
            .ValidateOnStart();
        services.AddOptions<SmsOptions>().Bind(config.GetSection(SmsOptions.Section));

        services.AddHealthChecks().AddDbContextCheck<IdentityDbContext>("identity-db");

        services.AddSingleton(TimeProvider.System);

        // Not set (or empty, as docker compose passes it): test environments get the mock, anything else the log.
        var provider = config[$"{SmsOptions.Section}:Provider"];
        if (string.IsNullOrWhiteSpace(provider))
            provider = env.IsDevelopment() || env.IsStaging() ? "Mock" : "Console";
        var mock = provider.Equals("Mock", StringComparison.OrdinalIgnoreCase);
        var fixedCode = config[$"{OtpOptions.Section}:FixedCode"];

        // A fixed code lets anyone log in to any account: never on the real server.
        if (env.IsProduction() && (mock || !string.IsNullOrEmpty(fixedCode)))
            throw new InvalidOperationException(
                "Sms:Provider=Mock and Otp:FixedCode are not allowed in Production. " +
                "Use them only with ASPNETCORE_ENVIRONMENT=Staging or Development.");

        if (provider.Equals("Nikita", StringComparison.OrdinalIgnoreCase))
            services.AddHttpClient<ISmsSender, NikitaSmsSender>(c => c.Timeout = TimeSpan.FromSeconds(10));
        else if (mock)
        {
            services.AddScoped<ISmsSender, MockSmsSender>();
            services.AddOptions<OtpOptions>()
                .Configure<IOptions<SmsOptions>>((otp, sms) => otp.FixedCode = sms.Value.MockCode);
        }
        else
            services.AddScoped<ISmsSender, ConsoleSmsSender>();

        services.AddOptions<OtpOptions>()
            .Validate(o => string.IsNullOrEmpty(o.FixedCode)
                           || (o.FixedCode.Length == o.CodeLength && o.FixedCode.All(char.IsAsciiDigit)),
                "Otp:FixedCode / Sms:MockCode must be digits, Otp:CodeLength long.");

        services.AddScoped<OtpService>();
        services.AddSingleton<TokenService>();
        services.AddScoped<AuthService>();
        services.AddScoped<UserAccounts>();
        services.AddScoped<AdminSeeder>();
        AdminSeeder.ParsePhones(config[AdminSeeder.Key]); // a typo in the admin list fails the start-up, not a login

        // Controllers of this module are picked up by the host's MVC; enums go over the wire as strings.
        services.AddControllers()
            .AddApplicationPart(typeof(DependencyInjection).Assembly)
            .AddJsonOptions(o => o.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter()));

        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer();
        services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
            .Configure<IOptions<JwtOptions>>((o, jwt) =>
            {
                o.MapInboundClaims = false;
                o.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidIssuer = jwt.Value.Issuer,
                    ValidAudience = jwt.Value.Audience,
                    IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwt.Value.Secret)),
                    ValidateIssuerSigningKey = true,
                    ClockSkew = TimeSpan.FromSeconds(30),
                    NameClaimType = "sub",
                    RoleClaimType = "role",
                };
            });
        services.AddAuthorization();
        return services;
    }

    /// <summary>Applies pending EF migrations. Call at startup when Database:MigrateOnStartup is true.</summary>
    public static async Task MigrateIdentityAsync(this IApplicationBuilder app)
    {
        using var scope = app.ApplicationServices.CreateScope();
        await scope.ServiceProvider.GetRequiredService<IdentityDbContext>().Database.MigrateAsync();
    }

    /// <summary>Gives the Admin role to the phones in Identity:AdminPhones. Safe to run on every start.</summary>
    public static async Task SeedIdentityAsync(this IApplicationBuilder app)
    {
        using var scope = app.ApplicationServices.CreateScope();
        await scope.ServiceProvider.GetRequiredService<AdminSeeder>().SeedAsync();
    }
}
