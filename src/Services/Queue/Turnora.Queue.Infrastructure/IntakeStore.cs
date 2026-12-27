using System.Diagnostics;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Turnora.Queue.Application;
using Turnora.Queue.Domain;

namespace Turnora.Queue.Infrastructure;

public sealed class IntakeStore(QueueDb db, TimeProvider clock) : IIntakeStore
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private static DateTimeOffset? Instant(long? value) => value.HasValue ? DateTimeOffset.FromUnixTimeMilliseconds(value.Value) : null;
    private static Visit View(VisitRow row) => new(row.VisitId, row.OfferingId, row.CustomerId,
        JsonSerializer.Deserialize<Snapshot>(row.SnapshotJson, Json)!, row.State, row.Version,
        Instant(row.ReservedStartUtc), Instant(row.ReservedEndUtc), Instant(row.CheckedInAt));

    private async Task<Counter> FindCounter(Guid tenant, CancellationToken ct) =>
        await db.Counters.SingleOrDefaultAsync(x => x.BusinessId == tenant, ct) ?? throw new IntakeFault(404, "calendar_missing");
    private IQueryable<VisitRow> Open(Guid tenant) => db.Visits.Where(x => x.BusinessId == tenant &&
        (x.State == "Booked" || x.State == "Waiting" || x.State == "InService"));

    public async Task<Visit?> Read(Actor actor, Guid? id, CancellationToken ct)
    {
        var rows = id.HasValue ? db.Visits.Where(x => x.BusinessId == actor.Tenant && x.VisitId == id) : Open(actor.Tenant);
        if (actor.Customer || !id.HasValue) rows = rows.Where(x => x.CustomerId == actor.Subject);
        var row = await rows.AsNoTracking().SingleOrDefaultAsync(ct);
        return row == null ? null : View(row);
    }
    public async Task<Availability> Windows(Guid tenant, DateOnly date, CancellationToken ct)
    {
        var counter = await FindCounter(tenant, ct);
        var windows = counter.Calendar().Windows(date, clock.GetUtcNow()).ToArray();
        if (windows.Length == 0) return new(counter.Zone, []);
        var first = windows[0].StartUtc.ToUnixTimeMilliseconds();
        var last = windows[^1].StartUtc.ToUnixTimeMilliseconds();
        var occupied = await db.Visits.Where(x => x.BusinessId == tenant && x.State != "Cancelled" &&
            x.ReservedStartUtc >= first && x.ReservedStartUtc <= last).Select(x => x.ReservedStartUtc).ToListAsync(ct);
        return new(counter.Zone, windows.Where(w => !occupied.Contains(w.StartUtc.ToUnixTimeMilliseconds())).ToArray());
    }
    public async Task<Visit?> Replay(IntakeCommand c, CancellationToken ct)
    {
        var prior = await db.Receipts.AsNoTracking().SingleOrDefaultAsync(x => x.BusinessId == c.Actor.Tenant &&
            x.ActorId == c.Actor.Subject && x.Operation == c.Operation && x.Key == c.Key, ct);
        if (prior == null) return null;
        if (prior.Fingerprint != c.Fingerprint) throw new IntakeFault(409, "key_reused");
        return JsonSerializer.Deserialize<Visit>(prior.Body, Json);
    }
    public async Task<Visit> Insert(IntakeCommand c, Snapshot snapshot, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        if (await Replay(c, ct) is {} prior) return prior;
        var tenant = c.Actor.Tenant;
        var counter = await FindCounter(tenant, ct);
        var now = clock.GetUtcNow();
        var time = now.ToUnixTimeMilliseconds();
        Arrival arrival;
        if (c.Start is {} start)
        {
            if (!counter.Calendar().Allows(start, now)) throw new IntakeFault(400, "invalid_window");
            if (await db.Visits.AnyAsync(v => v.BusinessId == tenant && v.State != "Cancelled" &&
                v.ReservedStartUtc == start.ToUnixTimeMilliseconds(), ct)) throw new IntakeFault(409, "window_taken");
            arrival = Arrival.Book(new Window(start, start.AddMinutes(30)));
        }
        else arrival = Arrival.WalkIn(now, counter.NextSequence);
        if (await Open(tenant).AnyAsync(v => v.CustomerId == c.CustomerId, ct)) throw new IntakeFault(409, "visit_open");
        if (arrival.Sequence.HasValue) counter.NextSequence++;
        var row = new VisitRow { BusinessId = tenant, VisitId = Guid.NewGuid(), CustomerId = c.CustomerId,
            OfferingId = c.OfferingId, SnapshotJson = JsonSerializer.Serialize(snapshot, Json), Version = 1, CreatedAt = time,
            State = arrival.State, ReservedStartUtc = arrival.Reservation?.StartUtc.ToUnixTimeMilliseconds(),
            ReservedEndUtc = arrival.Reservation?.EndUtc.ToUnixTimeMilliseconds(), CheckedInAt = arrival.CheckedInAt?.ToUnixTimeMilliseconds(),
            CheckInSequence = arrival.Sequence };
        db.Visits.Add(row);
        db.VisitHistory.Add(new History { BusinessId = tenant, VisitId = row.VisitId, Version = 1,
            Action = c.Operation, ActorId = c.Actor.Subject, OccurredAt = time });
        var eventId = Guid.NewGuid();
        var envelope = new { eventId, type = "VisitChanged", schemaVersion = 1, businessId = tenant,
            aggregateId = row.VisitId, aggregateVersion = 1, occurredAt = Instant(time),
            data = new { c.CustomerId, previousState = (string?)null, row.State, action = c.Operation } };
        db.Outbox.Add(new PendingEvent { EventId = eventId, BusinessId = tenant, VisitId = row.VisitId,
            Version = 1, Body = JsonSerializer.Serialize(envelope, Json), TraceParent = Activity.Current?.Id,
            TraceState = Activity.Current?.TraceStateString, NextAttemptAt = time });
        var visit = View(row);
        db.Receipts.Add(new CommandReceipt { BusinessId = tenant, ActorId = c.Actor.Subject, Key = c.Key,
            Operation = c.Operation, Fingerprint = c.Fingerprint, Body = JsonSerializer.Serialize(visit, Json),
            Status = 201, ETag = "\"1\"", CreatedAt = time });
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return visit;
    }
}
