using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Turnora.Queue.Application;
using Turnora.Queue.Domain;

namespace Turnora.Queue.Infrastructure;

public sealed partial class IntakeStore
{
    private static Visit[] Project(List<VisitRow> rows, DateTimeOffset now)
    {
        var visits = rows.OrderBy(r => r.CheckInSequence).Select(View).ToArray();
        var active = visits.SingleOrDefault(v => v.State == "InService");
        var ahead = active == null ? 0 : 1;
        var minutes = active?.StartedAt is {} started
            ? VisitFlow.RemainingMinutes(active.OfferingSnapshot.DurationMinutes, started, now) : 0;
        for (var i = 0; i < visits.Length; i++)
        {
            var visit = visits[i];
            if (visit.State != "Waiting") continue;
            visits[i] = visit with { AheadCount = ahead++, EstimatedWaitMinutes = (int)Math.Ceiling(minutes), AsOfUtc = now };
            minutes += visit.OfferingSnapshot.DurationMinutes;
        }
        return visits;
    }

    private async Task<Visit> CommandView(VisitRow row, DateTimeOffset now, CancellationToken ct)
    {
        if (row.State != "Waiting") return View(row);
        var peers = await db.Visits.AsNoTracking().Where(v => v.BusinessId == row.BusinessId && v.VisitId != row.VisitId &&
            (v.State == "InService" || v.State == "Waiting" && v.CheckInSequence < row.CheckInSequence)).ToListAsync(ct);
        peers.Add(row);
        return Project(peers, now).Single(v => v.VisitId == row.VisitId);
    }

    public async Task<Board> Board(Guid tenant, CancellationToken ct)
    {
        var counter = await FindCounter(tenant, ct);
        var now = clock.GetUtcNow();
        var zone = counter.Calendar().Zone;
        var midnight = TimeZoneInfo.ConvertTime(now, zone).Date;
        var since = new DateTimeOffset(TimeZoneInfo.ConvertTimeToUtc(midnight, zone)).ToUnixTimeMilliseconds();
        var until = new DateTimeOffset(TimeZoneInfo.ConvertTimeToUtc(midnight.AddDays(1), zone)).ToUnixTimeMilliseconds();
        var visits = Project(await db.Visits.AsNoTracking().Where(v => v.BusinessId == tenant &&
            (v.State == "Booked" || v.State == "Waiting" || v.State == "InService" || (v.EndedAt >= since && v.EndedAt < until))).ToListAsync(ct), now);
        return new(visits.SingleOrDefault(v => v.State == "InService"), visits.Where(v => v.State == "Waiting").ToArray(),
            visits.Where(v => v.State == "Booked").OrderBy(v => v.ReservedStartUtc).ToArray(),
            visits.Where(v => v.EndedAt.HasValue).OrderByDescending(v => v.EndedAt).ToArray(), now);
    }

    public async Task<Visit> Apply(FlowCommand c, CancellationToken ct)
    {
        if (c.Actor.Customer && c.Action != FlowAction.Cancel) throw new IntakeFault(403, "forbidden");
        var action = c.Action switch {
            FlowAction.CheckIn => "checkedIn", FlowAction.Dispatch => "started", FlowAction.Complete => "completed",
            FlowAction.Cancel => "cancelled", FlowAction.NoShow => "markedNoShow", _ => throw new ArgumentOutOfRangeException(nameof(c))
        };
        var tenant = c.Actor.Tenant;
        var fingerprint = $"{c.VisitId:D}/{c.ExpectedVersion}";
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var receipt = await db.Receipts.AsNoTracking().SingleOrDefaultAsync(r => r.BusinessId == tenant && r.ActorId == c.Actor.Subject &&
            r.Operation == action && r.Key == c.Key, ct);
        if (receipt != null)
        {
            if (receipt.Fingerprint != fingerprint) throw new IntakeFault(409, "key_reused");
            var original = JsonSerializer.Deserialize<Visit>(receipt.Body, Json)!;
            if (c.Actor.Customer && original.CustomerId != c.Actor.Subject) throw new IntakeFault(404, "not_found");
            return original;
        }
        var rows = db.Visits.Where(v => v.BusinessId == tenant);
        VisitRow row;
        if (c.Action == FlowAction.Dispatch)
        {
            if (await rows.AnyAsync(v => v.State == "InService", ct)) throw new IntakeFault(409, "counter_busy");
            row = await rows.Where(v => v.State == "Waiting").OrderBy(v => v.CheckInSequence).FirstOrDefaultAsync(ct)
                ?? throw new IntakeFault(409, "queue_empty");
        }
        else
        {
            row = await rows.SingleOrDefaultAsync(v => v.VisitId == c.VisitId && (!c.Actor.Customer || v.CustomerId == c.Actor.Subject), ct)
                ?? throw new IntakeFault(404, "not_found");
            if (row.Version != c.ExpectedVersion) throw new IntakeFault(412, "stale_version");
        }
        var now = clock.GetUtcNow();
        var time = now.ToUnixTimeMilliseconds();
        var previous = row.State;
        try { row.State = VisitFlow.Next(previous, c.Action, now, Instant(row.ReservedStartUtc), Instant(row.ReservedEndUtc)); }
        catch (InvalidTransition e) { throw new IntakeFault(409, e.Message); }
        if (c.Action == FlowAction.CheckIn)
        {
            row.CheckInSequence = (await FindCounter(tenant, ct)).NextSequence++;
            row.CheckedInAt = time;
        }
        else if (c.Action == FlowAction.Dispatch) row.StartedAt = time;
        else row.EndedAt = time;
        row.Version++;
        var visit = await CommandView(row, now, ct);
        Record(row, visit, previous, action, c.Actor.Subject, c.Key, fingerprint, 200, time);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return visit;
    }
}
