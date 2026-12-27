using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Turnora.Business.Application;
using Turnora.Business.Infrastructure;
using Turnora.Security;
using Turnora.Observability;

namespace Turnora.Business.Api;

internal static class BusinessHosting
{
    public static void AddCatalog(this WebApplicationBuilder builder)
    {
        var config = builder.Configuration;
        var connection = new SqliteConnectionStringBuilder(config.GetConnectionString("Business") ?? "Data Source=business.db")
            { ForeignKeys = true, DefaultTimeout = 1 };
        builder.Services.AddDbContext<BusinessDb>(o => o.UseSqlite(connection.ToString()));
        builder.Services.AddScoped<ICatalogStore, CatalogStore>();
        builder.Services.AddScoped<Catalog>();
        builder.Services.AddSingleton(TimeProvider.System);
        builder.Services.AddTurnoraBearer(config);
        if (builder.Environment.IsDevelopment()) builder.Services.DescribeBearerSecurity();
        builder.Services.AddHttpClient("identity-session", c =>
        {
            c.BaseAddress = new Uri(config["Services:Identity"] ?? "http://localhost:5001");
            c.Timeout = TimeSpan.FromSeconds(2);
        }).ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false });
        builder.Services.AddHealthChecks().AddCheck<BusinessHealth>("business-store", tags: ["ready"]);
        builder.WebHost.ConfigureKestrel(o => o.Limits.MaxRequestBodySize = 16384);
        builder.Services.Configure<RouteHandlerOptions>(o => o.ThrowOnBadRequest = false);
    }

    public static async Task InitializeCatalog(this WebApplication app)
    {
        await using var scope = app.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<BusinessDb>();
        var ct = app.Lifetime.ApplicationStopping;
        await db.Database.MigrateAsync(ct);
        foreach (var item in app.Configuration.GetSection("Business:Profiles").GetChildren())
        {
            var name = item["DisplayName"]?.Trim();
            if (!Guid.TryParse(item["BusinessId"], out var id) || id == Guid.Empty || string.IsNullOrEmpty(name) || name.Length > 120)
                throw new InvalidOperationException("Invalid business profile configuration.");
            if (await db.Businesses.FindAsync([id], ct) is { } existing)
            {
                if (existing.DisplayName != name) throw new InvalidOperationException("Configured profile conflicts with stored display name.");
            }
            else db.Businesses.Add(new BusinessRow { BusinessId = id, DisplayName = name });
        }
        await db.SaveChangesAsync(ct);
    }
}

internal sealed class BusinessHealth(BusinessDb db) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken ct) =>
        await db.Database.CanConnectAsync(ct) && !(await db.Database.GetPendingMigrationsAsync(ct)).Any()
            ? HealthCheckResult.Healthy() : HealthCheckResult.Unhealthy();
}
