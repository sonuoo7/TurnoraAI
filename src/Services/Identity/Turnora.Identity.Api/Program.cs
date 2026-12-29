using Turnora.Observability;
using Turnora.Security;
using Turnora.Identity.Application;
using Microsoft.Data.Sqlite;

namespace Turnora.Identity.Api;

public class Program
{
    public static async Task Main(string[] args)
    {
        var builder = WebApplication.CreateBuilder(args);
        builder.AddTurnoraDefaults("Identity");
        builder.WebHost.ConfigureKestrel(options => options.Limits.MaxRequestBodySize = 16384);
        builder.Services.Configure<RouteHandlerOptions>(options => options.ThrowOnBadRequest = false);
        builder.AddIdentity();
        var app = builder.Build();
        await app.InitializeStore();
        app.UseRequestLog();
        app.UseApiErrors();
        app.Use(async (context, next) =>
        {
            context.Response.Headers.CacheControl = "no-store";
            try { await next(); }
            catch (IdentityFault fault) { await ApiErrors.Problem(context, fault.Status, fault.Code); }
            catch (SqliteException busy) when (busy.SqliteErrorCode is 5 or 6)
            {
                context.Response.Headers.RetryAfter = "1";
                await ApiErrors.Problem(context, 503, "store_busy");
            }

        });
        app.MapTurnoraEndpoints();
        app.UseAuthentication();
        app.UseAuthorization();
        app.UseRateLimiter();
        app.MapIdentity();
        await app.RunAsync();
    }
}
