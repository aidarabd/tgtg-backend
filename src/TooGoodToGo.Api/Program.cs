using Microsoft.AspNetCore.HttpOverrides;
using Scalar.AspNetCore;
using TooGoodToGo.Identity;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllers();
builder.Services.AddOpenApi();
builder.Services.AddIdentityModule(builder.Configuration, builder.Environment);

// Behind a reverse proxy (Caddy) the app must trust X-Forwarded-* to see the real client IP and https scheme.
// Safe here because the API port is only reachable from the proxy inside the Docker network.
builder.Services.Configure<ForwardedHeadersOptions>(o =>
{
    o.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    o.KnownIPNetworks.Clear();
    o.KnownProxies.Clear();
});

var app = builder.Build();

app.UseForwardedHeaders();

if (app.Configuration.GetValue<bool>("Database:MigrateOnStartup"))
    await app.MigrateIdentityAsync();

if (app.Environment.IsDevelopment() || app.Configuration.GetValue<bool>("OpenApi:Enabled"))
{
    app.MapOpenApi();
    app.MapScalarApiReference();
}

if (app.Environment.IsDevelopment())
    app.UseHttpsRedirection(); // in production TLS is terminated by the proxy

app.UseAuthentication();
app.UseAuthorization();
app.MapControllers();
app.MapHealthChecks("/health").AllowAnonymous();

app.Run();
