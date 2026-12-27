using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Turnora.Identity.Application;
using Turnora.Identity.Infrastructure;
using Turnora.Security;
using Turnora.Observability;

namespace Turnora.Identity.Api;

internal static class IdentityHosting
{
    public static void AddIdentity(this WebApplicationBuilder builder)
    {
        var services = builder.Services;
        var config = builder.Configuration;
        var connection = new SqliteConnectionStringBuilder(config.GetConnectionString("Identity") ?? "Data Source=identity.db")
            { ForeignKeys = true, DefaultTimeout = 5 };
        services.AddDbContext<IdentityDb>(o => o.UseSqlite(connection.ToString()));
        services.AddScoped<IIdentityStore, IdentityStore>();
        services.AddSingleton<ICredentials, Credentials>();
        services.AddSingleton<TokenIssuer>();
        services.AddSingleton<ITokens>(scope => scope.GetRequiredService<TokenIssuer>());
        services.AddSingleton(TimeProvider.System);
        var policy = new TokenPolicy(config.GetValue("Jwt:AccessMinutes", 15), config.GetValue("Jwt:RefreshDays", 7));
        if (policy.AccessMinutes is < 1 or > 60 || policy.RefreshDays is < 1 or > 30)
            throw new InvalidOperationException("Invalid token lifetime.");
        services.AddSingleton(policy);
        services.AddScoped<IdentityService>();
        services.AddTurnoraBearer(config);
        if (builder.Environment.IsDevelopment()) services.DescribeBearerSecurity();
        services.PostConfigure<JwtBearerOptions>("Bearer", options =>
        {
            var validate = options.Events.OnTokenValidated;
            options.Events.OnTokenValidated = async context =>
            {
                await validate(context);
                if (context.Result?.Failure != null) return;
                var scope = context.HttpContext.RequestServices;
                var now = scope.GetRequiredService<TimeProvider>().GetUtcNow().ToUnixTimeMilliseconds();
                if (!await scope.GetRequiredService<IIdentityStore>().Active(
                    IdentityEndpoints.SessionFrom(context.Principal!), now, context.HttpContext.RequestAborted))
                    context.Fail("Session unavailable.");
            };
        });
        services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = 429;
            options.OnRejected = (context, _) =>
            {
                context.HttpContext.Response.Headers.RetryAfter = "60";
                return ValueTask.CompletedTask;
            };
            options.AddPolicy("credentials", context => Window(context.Connection.RemoteIpAddress?.ToString() ?? "local", 30));
            options.AddPolicy("registration", context => Window(context.User.FindFirst("sub")?.Value ?? "unknown", 10));
        });
        services.AddHealthChecks().AddCheck<StoreHealth>("identity-store", tags: ["ready"]);
    }

    private static RateLimitPartition<string> Window(string key, int permits) =>
        RateLimitPartition.GetFixedWindowLimiter(key, _ => new FixedWindowRateLimiterOptions
        { PermitLimit = permits, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 });

    public static async Task InitializeStore(this WebApplication app)
    {
        await using var scope = app.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<IdentityDb>();
        var ct = app.Lifetime.ApplicationStopping;
        await db.Database.MigrateAsync(ct);
        var identity = scope.ServiceProvider.GetRequiredService<IdentityService>();
        foreach (var item in app.Configuration.GetSection("Identity:Bootstrap").GetChildren())
            await identity.Bootstrap(item.GetValue<Guid>("BusinessId"), item["Email"] ?? "",
                item["Password"] ?? "", item["Role"] ?? "", ct);
    }
}
