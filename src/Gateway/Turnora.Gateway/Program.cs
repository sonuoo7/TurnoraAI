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
        builder.Services.AddOcelot(builder.Configuration);

        var app = builder.Build();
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
                foreach (var header in new[] { "X-Tenant-Id", "X-Business-Id", "X-User-Id", "X-Role" })
                    context.Request.Headers.Remove(header);
                await next();
            });
            branch.Run(proxy.Build());
        });
        await app.RunAsync();
    }
}
