using System.Security.Claims;
using System.Text.Json.Serialization;
using Turnora.Identity.Application;

namespace Turnora.Identity.Api;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record RegisterRequest(string Email, string Password);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record LoginRequest(string Login, string Password, Guid BusinessId);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record RefreshRequest(string RefreshToken);
public sealed record CustomerReference(Guid CustomerId);

internal static class IdentityEndpoints
{
    internal static Session SessionFrom(ClaimsPrincipal principal) => new(
        Guid.Parse(principal.FindFirstValue("sub")!), Guid.Parse(principal.FindFirstValue("business_id")!),
        Guid.Parse(principal.FindFirstValue("sid")!), principal.FindFirstValue("role")!);

    internal static void MapIdentity(this WebApplication app)
    {
        var auth = app.MapGroup("/api/v1/auth").WithTags("Identity");
        auth.MapPost("/register", async (RegisterRequest input, ClaimsPrincipal actor, IdentityService service, CancellationToken ct) =>
            Results.Json(await service.Register(SessionFrom(actor), input.Email, input.Password, ct), statusCode: 201))
            .RequireAuthorization("Owner").RequireRateLimiting("registration")
            .Produces<Profile>(201).ProducesProblem(400).ProducesProblem(401).ProducesProblem(403).ProducesProblem(409).ProducesProblem(429);
        auth.MapPost("/token", (LoginRequest input, IdentityService service, CancellationToken ct) =>
            service.Login(input.BusinessId, input.Login, input.Password, ct))
            .AllowAnonymous().RequireRateLimiting("credentials").Produces<TokenPair>().ProducesProblem(400).ProducesProblem(401).ProducesProblem(429);
        auth.MapPost("/refresh", (RefreshRequest input, IdentityService service, CancellationToken ct) =>
            service.Rotate(input.RefreshToken, ct))
            .AllowAnonymous().RequireRateLimiting("credentials").Produces<TokenPair>().ProducesProblem(401).ProducesProblem(429);
        auth.MapPost("/logout", async (ClaimsPrincipal actor, IdentityService service, CancellationToken ct) =>
        {
            await service.Logout(SessionFrom(actor), ct);
            return Results.NoContent();
        }).RequireAuthorization().Produces(204).ProducesProblem(401);
        auth.MapGet("/me", async (ClaimsPrincipal actor, IIdentityStore store, CancellationToken ct) =>
        {
            var session = SessionFrom(actor);
            return await store.Profile(session.UserId, session.BusinessId, ct) ?? throw IdentityFault.Denied();
        }).RequireAuthorization().Produces<Profile>().ProducesProblem(401);
        app.MapGet("/internal/v1/customers/{customerId:guid}", async (Guid customerId, ClaimsPrincipal actor, IIdentityStore store, CancellationToken ct) =>
        {
            var membership = await store.Membership(customerId, SessionFrom(actor).BusinessId, ct);
            return membership?.RoleName == "Customer" ? new CustomerReference(customerId) : throw new IdentityFault(404, "not_found");
        }).RequireAuthorization("Operator").Produces<CustomerReference>().ProducesProblem(403).ProducesProblem(404);
    }
}
