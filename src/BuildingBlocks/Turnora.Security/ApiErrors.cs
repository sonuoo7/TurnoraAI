using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.WebUtilities;

namespace Turnora.Security;

public static class ApiErrors
{
    public static Task Problem(HttpContext context, int status, string code) =>
        Results.Problem(statusCode: status, title: ReasonPhrases.GetReasonPhrase(status),
            extensions: new Dictionary<string, object?> { ["code"] = code, ["traceId"] = context.TraceIdentifier })
            .ExecuteAsync(context);

    public static void UseApiErrors(this WebApplication app) =>
        app.UseStatusCodePages(context =>
        {
            var status = context.HttpContext.Response.StatusCode;
            var code = status switch { 400 => "invalid_request", 401 => "authentication_failed",
                403 => "forbidden", 404 => "not_found", 429 => "rate_limited", _ => "request_failed" };
            return Problem(context.HttpContext, status, code);
        });
}
