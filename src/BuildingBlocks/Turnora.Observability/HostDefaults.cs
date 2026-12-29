using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Hosting;
using Serilog;
using Serilog.Formatting.Json;

namespace Turnora.Observability;

public static class HostDefaults
{
    public static void AddTurnoraDefaults(this WebApplicationBuilder builder, string service)
    {
        builder.ConfigureTelemetry(service);
        builder.Services.AddHostedService<DatabaseSpans>();
        builder.Services.Configure<Microsoft.AspNetCore.Routing.RouteHandlerOptions>(o => o.ThrowOnBadRequest = false);
        builder.Services.AddSerilog((_, log) => log
            // Keep only our structured, fixed templates. Framework and proxy diagnostics
            // can include raw WebSocket URLs, SQL or authentication exception text.
            .MinimumLevel.Override("Microsoft", Serilog.Events.LogEventLevel.Fatal)
            .MinimumLevel.Override("System", Serilog.Events.LogEventLevel.Fatal)
            .MinimumLevel.Override("Ocelot", Serilog.Events.LogEventLevel.Fatal)
            .Filter.ByIncludingOnly(e => e.Exception == null &&
                e.Properties.TryGetValue("SourceContext",out var source) && source is Serilog.Events.ScalarValue { Value: string category }
                && (category.StartsWith("Turnora.",StringComparison.Ordinal) || category == "Queue.Flow"))
            .Enrich.WithProperty("Service", service)
            .WriteTo.Console(new JsonFormatter()));

        builder.Services.AddHealthChecks()
            .AddCheck("host", () => HealthCheckResult.Healthy(), tags: ["ready"]);
        if (builder.Environment.IsDevelopment())
        {
            builder.Services.AddOpenApi();
            builder.Services.AddCors(options =>
            {
                options.AddDefaultPolicy(policy => policy.WithOrigins("http://localhost:5173").WithMethods("GET"));
                options.AddPolicy("identity-api", policy => policy.WithOrigins("http://localhost:5173")
                    .WithMethods("GET", "POST").WithHeaders("Authorization", "Content-Type"));
            });
        }
    }

    private static object Describe(HealthReport report) => new {
        status = report.Status.ToString(),
        checks = report.Entries.Select(pair => new {
            name = pair.Key, status = pair.Value.Status.ToString(),
            reason = pair.Value.Status == HealthStatus.Healthy ? "ok" : pair.Value.Description switch {
                "unreachable" => "unreachable", "migration_pending" => "migration_pending", "key_unavailable" => "key_unavailable",
                "Disconnected" => "broker_disconnected", "Disabled" => "broker_disabled", _ => "check_failed" }
        })
    };

    public static void MapTurnoraEndpoints(this WebApplication app)
    {
        app.MapGet("/health/live", () => TypedResults.Text("Healthy"))
            .WithName("Liveness");
        app.MapGet("/health/ready", async (HealthCheckService checks, CancellationToken token) =>
        {
            var report = await checks.CheckHealthAsync(check => check.Tags.Contains("ready"), token);
            var status = report.Status == HealthStatus.Healthy ? 200 : 503;
            if (status != 200) return Results.Json(Describe(report),statusCode:status);
            return Results.Text(report.Status.ToString(), statusCode: status);
        }).WithName("Readiness").Produces<string>(200, "text/plain").Produces<object>(503, "application/json");

        app.MapGet("/health/details", async (HealthCheckService checks, CancellationToken ct) =>
            Results.Json(Describe(await checks.CheckHealthAsync(ct))));
        if (app.Environment.IsDevelopment())
        {
            app.UseWhen(c => c.Request.Path.StartsWithSegments("/api/v1/auth"), b => b.UseCors("identity-api"));
            app.UseWhen(c => !c.Request.Path.StartsWithSegments("/api/v1/auth"), b => b.UseCors());
            app.MapOpenApi();
        }
    }
}
