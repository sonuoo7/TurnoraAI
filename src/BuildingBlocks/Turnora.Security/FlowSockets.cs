using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;

namespace Turnora.Security;

public static class FlowSockets
{
    public static void UseFlowSockets(this WebApplication app)
    {
        var origin = app.Configuration["Web:Origin"] ?? "http://localhost:5173";
        app.UseWebSockets();
        app.Use(async (context, next) =>
        {
            if (context.Request.Path.StartsWithSegments("/hubs/v1/flow") &&
                (context.WebSockets.IsWebSocketRequest || context.Request.Headers.ContainsKey("Origin")) &&
                !string.Equals(context.Request.Headers.Origin.ToString(), origin, StringComparison.Ordinal))
            {
                context.Response.StatusCode = 403;
                return;
            }
            await next();
        });
    }
}
