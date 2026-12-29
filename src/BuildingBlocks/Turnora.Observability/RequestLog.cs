using System.Diagnostics;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Turnora.Observability;

public static class RequestLog
{
    public static void UseRequestLog(this WebApplication app)
    {
        var log = app.Services.GetRequiredService<ILoggerFactory>().CreateLogger("Turnora.Request");
        app.Use(async (http,next) =>
        {
            var started = Stopwatch.GetTimestamp();
            var hub = http.Request.Path.StartsWithSegments("/hubs/v1/flow");
            var method = http.Request.Method switch { "POST" => "POST", "GET" => "GET", "OPTIONS" => "OPTIONS", _ => "OTHER" };
            var route = (http.GetEndpoint() as RouteEndpoint)?.RoutePattern.RawText ?? "unmatched";
            if (hub) route = "/hubs/v1/flow";
            // The gateway uses a branch instead of endpoint routing. Retain just
            // allowlisted route segments, even on a miss with arbitrary user input.
            else if (route == "unmatched" && http.Request.Path.StartsWithSegments("/api/v1",out var rest))
            {
                var segments = rest.Value!.Split('/',StringSplitOptions.RemoveEmptyEntries);
                route = "/api/v1/" + string.Join('/',segments.Take(3).Select(Segment));
            }
            var request = Activity.Current;
            request?.SetTag("http.route",route);
            try { await next(); }
            finally
            {
                var status = http.RequestAborted.IsCancellationRequested ? 499 : http.Response.StatusCode;
                var elapsed = Stopwatch.GetElapsedTime(started);
                var code = http.Items["turnora.error"] as string ?? (status >= 400 ? "request_failed" : "ok");
                if (!http.Request.Path.StartsWithSegments("/health"))
                {
                    Telemetry.Latency.Record(elapsed.TotalSeconds, new("http.route",route), new("http.request.method",method),
                        new("http.response.status_code",status));
                    log.Log(status >= 500 ? LogLevel.Error : status >= 400 ? LogLevel.Warning : LogLevel.Information,
                        "HTTP {Method} {Route} returned {Status} in {ElapsedMs} ms with {Code} and correlation {CorrelationId}",
                        method,route,status,Math.Round(elapsed.TotalMilliseconds,2),code,request?.TraceId.ToString() ?? http.TraceIdentifier);
                }
            }
        });
    }

    private static string Segment(string value) => value switch
    {
        "auth" or "me" or "token" or "register" or "refresh" or "logout" or "business" or "offerings" or "queue"
        or "dispatch" or "windows" or "visits" or "bookings" or "walk-ins" or "mine" or "check-in"
        or "cancel" or "complete" or "no-show" or "notifications" => value,
        _ => "{id}"
    };
}
