using Microsoft.Extensions.Diagnostics.HealthChecks;
using Ocelot.DependencyInjection;
using Ocelot.Middleware;
using Turnora.Observability;
using Turnora.Security;

namespace Turnora.Gateway;

public class Program
{
    public static async Task Main(string[] args)
    {
        var builder = WebApplication.CreateBuilder(args);
        builder.AddTurnoraDefaults("Gateway");
        builder.Configuration.AddJsonFile("ocelot.json", optional: false);
        builder.Services.AddTurnoraBearer(builder.Configuration);
        var downstream = builder.Configuration.GetSection("Routes").GetChildren()
            .SelectMany(route => route.GetSection("DownstreamHostAndPorts").GetChildren());
        foreach (var host in downstream)
        {
            var name = host["Port"] switch { "5001" => "identity", "5002" => "business",
                "5003" => "queue", "5004" => "notification", _ => null };
            if (name != null && builder.Configuration["Downstream:" + name] is { } address)
                builder.Configuration[host.Path + ":Host"] = address;
        }
        builder.Services.AddOcelot(builder.Configuration);
        if (builder.Environment.IsProduction())
        {
            // Routes are loaded at startup. Keep a missing public key visible to the
            // deployer without tying gateway readiness to downstream availability.
            builder.Services.AddHealthChecks().AddCheck("verification-key", () =>
            {
                if (builder.Configuration["Jwt:PublicKeyPath"] is not { Length: > 0 } path)
                    return HealthCheckResult.Unhealthy("key_unavailable");
                BearerSecurity.LoadKey(path, false);
                return HealthCheckResult.Healthy();
            }, tags: ["ready"]);
        }

        var app = builder.Build();
        app.UseRequestLog();
        app.UseApiErrors();
        app.UseFlowSockets();
        app.UseAuthentication();
        app.Use(async (context, next) =>
        {
            if (context.Request.Path.StartsWithSegments("/hubs/v1/flow") && context.User.Identity?.IsAuthenticated != true)
            {
                context.Response.StatusCode = 401;
                return;
            }
            await next();
        });
        app.MapTurnoraEndpoints();
        var proxy = ((IApplicationBuilder)app).New();
        await proxy.UseOcelot();
        app.UseWhen(context => context.Request.Path.StartsWithSegments("/hubs/v1/flow")
            || context.Request.Path.StartsWithSegments("/api/v1/notifications")
            || context.Request.Path.StartsWithSegments("/api/v1/auth")
            || context.Request.Path.StartsWithSegments("/api/v1/queue")
            || context.Request.Path.StartsWithSegments("/api/v1/windows")
            || context.Request.Path.StartsWithSegments("/api/v1/visits")
            || context.Request.Path.StartsWithSegments("/api/v1/business")
            || context.Request.Path.StartsWithSegments("/api/v1/offerings")
            || (app.Environment.IsDevelopment() && context.Request.Path.StartsWithSegments("/dev/services")), branch =>
        {
            branch.Use(async (context, next) =>
            {
                context.Response.Headers.CacheControl = "no-store";
                // HttpClient injects the proxy's outgoing child context. Copying a browser
                // parent would bypass the gateway span. Never forward client baggage.
                foreach (var field in new[] { "traceparent", "baggage", "tracestate", "X-Correlation-ID", "Request-Id" })
                    context.Request.Headers.Remove(field);
                foreach (var header in new[] { "X-Tenant-Id", "X-Business-Id", "X-User-Id", "X-Role" })
                    context.Request.Headers.Remove(header);
                await next();
            });
            branch.Run(proxy.Build());
        });
        await app.RunAsync();
    }
}
