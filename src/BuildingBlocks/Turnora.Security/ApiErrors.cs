using System.Diagnostics;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Logging;

namespace Turnora.Security;

public static class ApiErrors
{
    public static Task Problem(HttpContext context, int status, string code)
    {
        if (status == 503 && !context.Response.Headers.ContainsKey("Retry-After"))
            context.Response.Headers.RetryAfter = "1";
        context.Response.Headers.CacheControl = "private, no-store";
        context.Items["turnora.error"] = code;
        return Results.Problem(statusCode: status, title: ReasonPhrases.GetReasonPhrase(status),
            type: "about:blank",
            extensions: new Dictionary<string,object?> { ["code"] = code, ["traceId"] = context.TraceIdentifier })
            .ExecuteAsync(context);
    }

    public static void UseApiErrors(this WebApplication app)
    {
        app.Use(async (context,next) =>
        {
            var trace = Activity.Current?.TraceId.ToString() ?? Guid.NewGuid().ToString("N");
            context.TraceIdentifier = trace;
            context.Response.OnStarting(() =>
            {
                context.Response.Headers["X-Correlation-ID"] = trace;
                return Task.CompletedTask;
            });
            try { await next(); }
            catch (Exception ex) when (!context.Response.HasStarted && !context.RequestAborted.IsCancellationRequested)
            {
                if (ex is BadHttpRequestException bad)
                    await Problem(context,bad.StatusCode,"invalid_request");
                else if (ex is HttpRequestException or OperationCanceledException or TimeoutException)
                    await Problem(context,503,"dependency_unavailable");
                else
                {
                    app.Logger.LogError("Unhandled request failure {ErrorType}",ex.GetType().Name);
                    await Problem(context,500,"internal_error");
                }
            }
        });
        app.UseStatusCodePages(page =>
        {
            var http = page.HttpContext;
            var status = http.Response.StatusCode;
            var code = status switch {
                400 => "invalid_request", 401 => "authentication_failed", 403 => "forbidden", 404 => "not_found",
                412 => "stale_version", 428 => "precondition_required", 429 => "rate_limited",
                502 or 503 or 504 => "dependency_unavailable", 500 => "internal_error", _ => "request_failed"
            };
            return Problem(http, status is 502 or 504 ? 503 : status, code);
        });
    }
}
