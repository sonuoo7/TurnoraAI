using System.Net;
using System.Net.Http.Headers;
using System.Security.Claims;
using System.Text.Json.Serialization;
using Microsoft.Data.Sqlite;
using Turnora.Business.Application;
using Turnora.Business.Domain;
using Turnora.Security;

namespace Turnora.Business.Api;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record OfferingInput(string? Name, int DurationMinutes, string?[]? Checklist);

internal static class CatalogEndpoints
{
    private static Guid Claim(ClaimsPrincipal user, string name) => Guid.Parse(user.FindFirstValue(name)!);

    public static void MapCatalog(this WebApplication app)
    {
        var catalog = app.MapGroup("").RequireAuthorization().WithTags("Business catalog")
            .AddEndpointFilter<SessionCheck>();
        catalog.MapGet("/api/v1/business", (ClaimsPrincipal user, Catalog service, CancellationToken ct) =>
            service.Profile(Claim(user, "business_id"), ct));
        catalog.MapGet("/api/v1/offerings", (ClaimsPrincipal user, Catalog service, CancellationToken ct) =>
            service.List(Claim(user, "business_id"), ct));
        catalog.MapGet("/internal/v1/offerings/{offeringId:guid}", (Guid offeringId, ClaimsPrincipal user, Catalog service, CancellationToken ct) =>
            service.Find(Claim(user, "business_id"), offeringId, ct));
        catalog.MapPost("/api/v1/offerings", async (OfferingInput input, HttpContext context, Catalog service, CancellationToken ct) =>
        {
            if (!Guid.TryParseExact(context.Request.Headers["Idempotency-Key"], "D", out var key))
                throw new CatalogFault(400, "invalid_idempotency_key");
            var result = await service.Create(Claim(context.User, "business_id"), Claim(context.User, "sub"), key,
                input.Name, input.DurationMinutes, input.Checklist, ct);
            return Results.Json(result.Body, statusCode: result.Status);
        }).RequireAuthorization("Owner").Produces<Offering>(201).ProducesProblem(400).ProducesProblem(403).ProducesProblem(409);
    }

    public static void UseCatalogErrors(this WebApplication app)
    {
        app.UseApiErrors();
        app.Use(async (context, next) =>
        {
            context.Response.Headers.CacheControl = "private, no-store";
            try { await next(); }
            catch (InvalidOffering) { await ApiErrors.Problem(context, 400, "invalid_offering"); }
            catch (CatalogFault error)
            {
                if (error.Status == 503) context.Response.Headers.RetryAfter = "1";
                await ApiErrors.Problem(context, error.Status, error.Code);
            }
            catch (SqliteException error) when (error.SqliteErrorCode is 5 or 6)
            {
                context.Response.Headers.RetryAfter = "1";
                await ApiErrors.Problem(context, 503, "store_busy");
            }
            catch (Exception error) when (!context.Response.HasStarted && !context.RequestAborted.IsCancellationRequested)
            {
                app.Logger.LogError("Business request {TraceId} failed with {ErrorType}", context.TraceIdentifier, error.GetType().Name);
                await ApiErrors.Problem(context, 500, "internal_error");
            }
        });
    }
}

internal sealed class SessionCheck(IHttpClientFactory clients) : IEndpointFilter
{
    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        var http = context.HttpContext;
        using var client = clients.CreateClient("identity-session");
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/v1/auth/me");
        request.Headers.Authorization = AuthenticationHeaderValue.Parse(http.Request.Headers.Authorization.ToString());
        try
        {
            using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, http.RequestAborted);
            if (response.StatusCode == HttpStatusCode.Unauthorized) throw new CatalogFault(401, "authentication_failed");
            if (!response.IsSuccessStatusCode) throw new CatalogFault(503, "identity_unavailable");
        }
        catch (HttpRequestException) { throw new CatalogFault(503, "identity_unavailable"); }
        catch (OperationCanceledException) when (!http.RequestAborted.IsCancellationRequested)
        { throw new CatalogFault(503, "identity_unavailable"); }
        return await next(context);
    }
}
