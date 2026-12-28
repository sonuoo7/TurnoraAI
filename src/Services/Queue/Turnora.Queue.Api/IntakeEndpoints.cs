using System.Globalization;
using System.Security.Claims;
using System.Text.Json.Serialization;
using Turnora.Queue.Application;
using Turnora.Queue.Domain;

namespace Turnora.Queue.Api;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record BookingInput(Guid OfferingId, string StartUtc);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record WalkInInput(Guid OfferingId, Guid CustomerId);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record FlowInput();

internal static class IntakeEndpoints
{
    private static Actor Caller(HttpContext context) => new(Guid.Parse(context.User.FindFirstValue("business_id")!),
        Guid.Parse(context.User.FindFirstValue("sub")!), context.User.IsInRole("Customer"));
    private static Guid Key(HttpContext context) => Guid.TryParseExact(context.Request.Headers["Idempotency-Key"], "D", out var key)
        && key != Guid.Empty ? key : throw new IntakeFault(400, "invalid_idempotency_key");
    private static IResult Single(HttpContext context, Visit visit, int status)
    {
        context.Response.Headers.ETag = $"\"{visit.Version}\"";
        return Results.Json(visit, statusCode: status);
    }
    private static async Task<IResult> Apply(HttpContext http, IFlowStore store, FlowAction action, Guid? id, CancellationToken ct)
    {
        int? version = null;
        if (id.HasValue)
        {
            var tag = http.Request.Headers.IfMatch.ToString();
            if (tag.Length == 0) throw new IntakeFault(428, "precondition_required");
            if (tag.Length < 3 || tag[0] != '"' || tag[^1] != '"' ||
                !int.TryParse(tag.AsSpan(1, tag.Length - 2), NumberStyles.None, CultureInfo.InvariantCulture, out var value) || value < 1)
                throw new IntakeFault(400, "invalid_precondition");
            version = value;
        }
        var result = await store.Apply(new(Caller(http), Key(http), action, id, version), ct);
        http.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger("Queue.Flow")
            .LogInformation("Queue command {Action} returned {State} at version {Version}", action, result.State, result.Version);
        return Single(http, result, 200);
    }
    public static void MapIntake(this WebApplication app)
    {
        var api = app.MapGroup("/api/v1").WithTags("Scheduling and intake").RequireAuthorization()
            .AddEndpointFilter(async (context, next) => {
                var http = context.HttpContext;
                var directory = http.RequestServices.GetRequiredService<QueueDirectory>();
                using var session = await directory.Get("Identity", "/api/v1/auth/me", http.RequestAborted);
                return await next(context);
            });
        api.MapGet("/queue", (HttpContext http, IFlowStore store, CancellationToken ct) => store.Board(Caller(http).Tenant, ct))
            .RequireAuthorization("Operator");
        api.MapPost("/queue/dispatch", (FlowInput input, HttpContext http, IFlowStore store, CancellationToken ct) =>
            Apply(http, store, FlowAction.Dispatch, null, ct)).RequireAuthorization("Operator").Produces<Visit>();
        foreach (var (route, action) in new[] { ("check-in", FlowAction.CheckIn), ("complete", FlowAction.Complete),
            ("cancel", FlowAction.Cancel), ("no-show", FlowAction.NoShow) })
        {
            var endpoint = api.MapPost("/visits/{visitId:guid}/" + route,
                (Guid visitId, FlowInput input, HttpContext http, IFlowStore store, CancellationToken ct) =>
                    Apply(http, store, action, visitId, ct)).Produces<Visit>().ProducesProblem(412).ProducesProblem(428);
            if (action != FlowAction.Cancel) endpoint.RequireAuthorization("Operator");
        }
        api.MapGet("/windows", (string date, HttpContext http, IIntakeStore store, CancellationToken ct) =>
            DateOnly.TryParseExact(date, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day)
                ? store.Windows(Caller(http).Tenant, day, ct) : throw new IntakeFault(400, "invalid_date"));
        api.MapPost("/visits/bookings", async (BookingInput input, HttpContext http, Intake intake, CancellationToken ct) => {
            if (input.StartUtc is null || !(input.StartUtc.EndsWith('Z') || input.StartUtc.EndsWith("+00:00", StringComparison.Ordinal)) ||
                !DateTimeOffset.TryParseExact(input.StartUtc, ["yyyy-MM-dd'T'HH:mm:ssK","yyyy-MM-dd'T'HH:mm:ss.FFFFFFFK"],
                    CultureInfo.InvariantCulture, DateTimeStyles.None, out var start)) throw new IntakeFault(400, "invalid_window");
            var actor = Caller(http);
            return Single(http, await intake.Submit(new(actor, Key(http), actor.Subject, input.OfferingId, start), ct), 201);
        }).RequireAuthorization("Customer").Produces<Visit>(201);
        api.MapPost("/visits/walk-ins", async (WalkInInput input, HttpContext http, Intake intake, CancellationToken ct) =>
            Single(http, await intake.Submit(new(Caller(http), Key(http), input.CustomerId, input.OfferingId, null), ct), 201))
            .RequireAuthorization("Operator").Produces<Visit>(201);
        api.MapGet("/visits/mine", async (HttpContext http, IIntakeStore store, CancellationToken ct) =>
            new { visit = await store.Read(Caller(http), null, ct) }).RequireAuthorization("Customer");
        api.MapGet("/visits/{visitId:guid}", async (Guid visitId, HttpContext http, IIntakeStore store, CancellationToken ct) =>
            Single(http, await store.Read(Caller(http), visitId, ct) ?? throw new IntakeFault(404, "not_found"), 200)).Produces<Visit>();
    }
}
