using System.Security.Claims;
using System.Security.Cryptography;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.EntityFrameworkCore;
using Turnora.Messaging;
using Turnora.Observability;
using Turnora.Security;

namespace Turnora.Notification.Api;

public class Program
{
    public static async Task Main(string[] args)
    {
        var builder = WebApplication.CreateBuilder(args);
        builder.AddTurnoraDefaults("Notification");
        var services = builder.Services;
        services.AddTurnoraBearer(builder.Configuration);
        services.AddSignalR(o => { o.MaximumReceiveMessageSize = 4096; });
        services.AddDataProtection();
        services.AddDbContext<NoticeDb>(o => o.UseSqlite(builder.Configuration.GetConnectionString("Notification")
            ?? "Data Source=notification.db;Default Timeout=2"));
        services.AddScoped<NoticeQuery>();
        services.AddHealthChecks().AddCheck<NoticeHealth>("notification-store", tags: ["ready"]);
        services.AddSingleton<FlowHints>();
        services.AddSingleton(BrokerSettings.From(builder.Configuration));
        services.AddSingleton<BrokerStatus>();
        services.AddHostedService<NoticeConsumer>();
        services.AddHealthChecks().AddCheck<BrokerStatus>("amqp", tags: ["broker"]);
        services.AddHttpClient("Identity", c => {
            c.BaseAddress = new Uri(builder.Configuration["Services:Identity"] ?? "http://localhost:5001");
            c.Timeout = TimeSpan.FromSeconds(2);
        }).ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false });

        var app = builder.Build();
        await using (var scope = app.Services.CreateAsyncScope())
            await scope.ServiceProvider.GetRequiredService<NoticeDb>().Database.MigrateAsync();

        app.UseRequestLog();
        app.UseApiErrors();
        app.UseFlowSockets();
        app.MapTurnoraEndpoints();
        app.UseAuthentication();
        app.UseAuthorization();
        app.Use(async (context, next) =>
        {
            if (!context.Request.Path.StartsWithSegments("/hubs/v1/flow") && !context.Request.Path.StartsWithSegments("/api/v1/notifications"))
            {
                await next();
                return;
            }
            context.Response.Headers.CacheControl = "private, no-store";
            var bearer = await context.GetTokenAsync("access_token");
            if (string.IsNullOrEmpty(bearer)) { context.Response.StatusCode = 401; return; }
            using var client = context.RequestServices.GetRequiredService<IHttpClientFactory>().CreateClient("Identity");
            using var request = new HttpRequestMessage(HttpMethod.Get, "/api/v1/auth/me");
            request.Headers.Authorization = new("Bearer", bearer);
            try
            {
                using var result = await client.SendAsync(request, context.RequestAborted);
                if (!result.IsSuccessStatusCode)
                {
                    context.Response.StatusCode = (int)result.StatusCode is 401 or 403 ? 401 : 503;
                    return;
                }
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
            {
                context.Response.StatusCode = 503;
                return;
            }
            await next();
        });
        app.MapGet("/api/v1/notifications", async (ClaimsPrincipal user, NoticeQuery query, int? limit, string? cursor, CancellationToken ct) =>
        {
            if (limit is < 1 or > 100 || cursor?.Length > 2048) return Results.BadRequest();
            try
            {
                return Results.Ok(await query.List(Guid.Parse(user.FindFirstValue("business_id")!),
                    Guid.Parse(user.FindFirstValue("sub")!), limit ?? 20, cursor, ct));
            }
            catch (CryptographicException) { return Results.BadRequest(); }
        }).RequireAuthorization("Customer");
        app.MapHub<FlowHub>("/hubs/v1/flow", options => {
            options.Transports = HttpTransportType.WebSockets;
            options.CloseOnAuthenticationExpiration = true;
        }).RequireAuthorization();
        app.MapHealthChecks("/health/broker", new() { Predicate = r => r.Tags.Contains("broker") });
        await app.RunAsync();
    }
}
