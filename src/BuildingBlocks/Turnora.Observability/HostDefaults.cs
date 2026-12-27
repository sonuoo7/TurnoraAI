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
        builder.Services.AddSerilog((_, log) => log
            .MinimumLevel.Override("Microsoft.AspNetCore.Hosting.Diagnostics", Serilog.Events.LogEventLevel.Warning)
            .MinimumLevel.Override("Microsoft.EntityFrameworkCore.Database.Command", Serilog.Events.LogEventLevel.Warning)
            .MinimumLevel.Override("Ocelot", Serilog.Events.LogEventLevel.Warning)
            .Enrich.FromLogContext()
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

    public static void MapTurnoraEndpoints(this WebApplication app)
    {
        app.MapGet("/health/live", () => TypedResults.Text("Healthy"))
            .WithName("Liveness");
        app.MapGet("/health/ready", async (HealthCheckService checks, CancellationToken token) =>
        {
            var report = await checks.CheckHealthAsync(check => check.Tags.Contains("ready"), token);
            var status = report.Status == HealthStatus.Healthy ? 200 : 503;
            return Results.Text(report.Status.ToString(), statusCode: status);
        }).WithName("Readiness").Produces<string>(200, "text/plain").Produces<string>(503, "text/plain");

        if (app.Environment.IsDevelopment())
        {
            app.UseWhen(c => c.Request.Path.StartsWithSegments("/api/v1/auth"), b => b.UseCors("identity-api"));
            app.UseWhen(c => !c.Request.Path.StartsWithSegments("/api/v1/auth"), b => b.UseCors());
            app.MapOpenApi();
        }
    }
}
