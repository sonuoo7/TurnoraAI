using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Turnora.Observability;
using Turnora.Queue.Application;
using Turnora.Queue.Infrastructure;
using Turnora.Security;
using Turnora.Messaging;

namespace Turnora.Queue.Api;

public class Program
{
    public static Task Main(string[] args) => Run(WebApplication.CreateBuilder(args), TimeProvider.System);

    public static async Task Run(WebApplicationBuilder builder, TimeProvider clock)
    {
        builder.AddTurnoraDefaults("Queue");
        var services = builder.Services;
        services.AddTurnoraBearer(builder.Configuration);
        if (builder.Environment.IsDevelopment()) services.DescribeBearerSecurity();
        var connection = new SqliteConnectionStringBuilder(builder.Configuration.GetConnectionString("Queue") ?? "Data Source=queue.db")
            { ForeignKeys = true, DefaultTimeout = 1 };
        services.AddDbContext<QueueDb>(o => o.UseSqlite(connection.ToString()));
        services.AddSingleton(clock);
        services.AddSingleton(BrokerSettings.From(builder.Configuration));
        services.AddSingleton<BrokerStatus>();
        services.AddHostedService<OutboxPublisher>();
        services.AddHealthChecks().AddCheck<BrokerStatus>("amqp", tags: ["broker"]);
        services.AddHttpContextAccessor();
        services.AddScoped<QueueDirectory>();
        services.AddScoped<IDirectory>(s => s.GetRequiredService<QueueDirectory>());
        services.AddScoped<IIntakeStore, IntakeStore>();
        services.AddScoped<IFlowStore, IntakeStore>();
        services.AddScoped<Intake>();
        services.AddHealthChecks().AddCheck<QueueHealth>("queue-store", tags: ["ready"]);
        foreach (var (name, port) in new[] { ("Identity", 5001), ("Business", 5002) })
            services.AddHttpClient(name, c => {
                c.BaseAddress = new Uri(builder.Configuration["Services:" + name] ?? $"http://localhost:{port}");
                c.Timeout = TimeSpan.FromSeconds(2);
            }).ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false });
        services.Configure<RouteHandlerOptions>(o => o.ThrowOnBadRequest = false);
        builder.WebHost.ConfigureKestrel(o => o.Limits.MaxRequestBodySize = 16384);
        var app = builder.Build();
        await using (var scope = app.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<QueueDb>();
            await db.Database.MigrateAsync();
            foreach (var item in app.Configuration.GetSection("Queue:Counters").GetChildren())
            {
                var counter = new Counter { BusinessId = Guid.Parse(item["BusinessId"]!), Zone = item["Zone"] ?? "UTC",
                    Opens = item["Opens"] ?? "09:00", Closes = item["Closes"] ?? "17:00" };
                var cal = counter.Calendar();
                if (counter.BusinessId == Guid.Empty || cal.Zone.SupportsDaylightSavingTime || cal.Closes <= cal.Opens || cal.Closes - cal.Opens < TimeSpan.FromMinutes(30))
                    throw new InvalidOperationException("Invalid counter calendar.");
                var old = await db.Counters.FindAsync(counter.BusinessId);
                if (old == null) db.Counters.Add(counter);
                else if (old.Zone != counter.Zone || old.Opens != counter.Opens || old.Closes != counter.Closes)
                    throw new InvalidOperationException("Configured calendar conflicts with persisted calendar.");
            }
            await db.SaveChangesAsync();
        }
        app.UseApiErrors();
        app.Use(async (context, next) => {
            context.Response.Headers.CacheControl = "private, no-store";
            try { await next(); }
            catch (IntakeFault fault) {
                if (fault.Status == 503) context.Response.Headers.RetryAfter = "1";
                await ApiErrors.Problem(context, fault.Status, fault.Code);
            }
            catch (DbUpdateConcurrencyException) {
                await ApiErrors.Problem(context, 412, "stale_version");
            }
            catch (Exception e) when (e.GetBaseException() is SqliteException { SqliteErrorCode: 5 or 6 }) {
                context.Response.Headers.RetryAfter = "1";
                await ApiErrors.Problem(context, 503, "store_busy");
            }
            catch (Exception error) when (!context.Response.HasStarted && !context.RequestAborted.IsCancellationRequested) {
                app.Logger.LogError("Queue request {TraceId} failed with {ErrorType}", context.TraceIdentifier, error.GetType().Name);
                await ApiErrors.Problem(context, 500, "internal_error");
            }
        });
        app.MapTurnoraEndpoints();
        app.UseAuthentication();
        app.UseAuthorization();
        app.MapIntake();
        app.MapGet("/health/outbox", async (QueueDb db, CancellationToken ct) =>
        {
            var oldest = await (from row in db.Outbox
                                where row.PublishedAt == null
                                join history in db.VisitHistory
                                    on new { row.BusinessId, row.VisitId, row.Version }
                                    equals new { history.BusinessId, history.VisitId, history.Version }
                                select (long?)history.OccurredAt).MinAsync(ct);
            var now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            return new { oldestPendingSeconds = oldest.HasValue ? Math.Max(0, now - oldest.Value) / 1000 : 0 };
        });
        app.MapHealthChecks("/health/broker", new() { Predicate = r => r.Tags.Contains("broker") });
        await app.RunAsync();
    }
}

internal sealed class QueueHealth(QueueDb db) : Microsoft.Extensions.Diagnostics.HealthChecks.IHealthCheck
{
    public async Task<Microsoft.Extensions.Diagnostics.HealthChecks.HealthCheckResult> CheckHealthAsync(
        Microsoft.Extensions.Diagnostics.HealthChecks.HealthCheckContext context, CancellationToken ct) =>
        await db.Database.CanConnectAsync(ct) && !(await db.Database.GetPendingMigrationsAsync(ct)).Any()
            ? Microsoft.Extensions.Diagnostics.HealthChecks.HealthCheckResult.Healthy() : Microsoft.Extensions.Diagnostics.HealthChecks.HealthCheckResult.Unhealthy();
}
