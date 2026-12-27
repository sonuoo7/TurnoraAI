using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Turnora.Queue.Application;
using Turnora.Queue.Domain;
using Turnora.Queue.Infrastructure;
using Xunit;

namespace Turnora.Services.Tests;

public sealed class QueueIntakeTests : IAsyncLifetime
{
    private readonly string file = Path.Combine(Path.GetTempPath(), $"turnora-intake-{Guid.NewGuid()}.db");
    private readonly Guid tenant = Guid.NewGuid();
    private readonly Guid offering = Guid.NewGuid();
    private readonly DateTimeOffset start = new(DateTime.UtcNow.Date.AddDays(1).AddHours(9));
    private readonly Snapshot snapshot = new("Assessment", 20, ["Bring charger"]);
    private QueueDb Connect() => new(new DbContextOptionsBuilder<QueueDb>().UseSqlite($"Data Source={file};Pooling=False;Foreign Keys=True;Default Timeout=1").Options);
    private IntakeStore Store(QueueDb db) => new(db, TimeProvider.System);
    private IntakeCommand Booking()
    {
        var actor = new Actor(tenant, Guid.NewGuid(), true);
        return new(actor, Guid.NewGuid(), actor.Subject, offering, start);
    }
    public async Task InitializeAsync()
    {
        await using var db = Connect();
        await db.Database.MigrateAsync();
        db.Counters.Add(new Counter { BusinessId = tenant });
        await db.SaveChangesAsync();
    }
    public Task DisposeAsync()
    {
        foreach (var suffix in new[] { "", "-wal", "-shm" }) File.Delete(file + suffix);
        return Task.CompletedTask;
    }
    [Fact]
    public void CalendarUsesBusinessDateAndExcludesStartedAndPartialWindows()
    {
        var zone = TimeZoneInfo.CreateCustomTimeZone("Demo", TimeSpan.FromHours(5), "Demo", "Demo");
        var cal = new CounterCalendar(zone, new(9, 0), new(10, 10));
        var now = new DateTimeOffset(2026, 1, 1, 4, 0, 0, TimeSpan.Zero);
        var today = new DateOnly(2026, 1, 1);
        Assert.Equal(now.AddMinutes(30), Assert.Single(cal.Windows(today, now)).StartUtc);
        Assert.Equal(2, cal.Windows(today.AddDays(6), now).Count());
        Assert.Empty(cal.Windows(today.AddDays(7), now));
        Assert.False(cal.Allows(now.AddMinutes(31), now));
    }
    [Fact]
    public async Task CompetingBookingsHaveOneWinnerAndDurableAtomicJournal()
    {
        async Task<string> Run(IntakeCommand c)
        {
            await using var db = Connect();
            try { await Store(db).Insert(c, snapshot, default); return "created"; }
            catch (IntakeFault fault) { return fault.Code; }
        }
        var results = await Task.WhenAll(Task.Run(() => Run(Booking())), Task.Run(() => Run(Booking())));
        Assert.Contains("created", results);
        Assert.Contains("window_taken", results);
        await using var reopened = Connect();
        var row = Assert.Single(await reopened.Visits.ToListAsync());
        Assert.Null(row.CheckInSequence);
        Assert.Single(await reopened.Receipts.ToListAsync());
        Assert.Equal("booked", Assert.Single(await reopened.VisitHistory.ToListAsync()).Action);
        var pending = Assert.Single(await reopened.Outbox.ToListAsync());
        using var json = JsonDocument.Parse(pending.Body);
        Assert.Equal(row.VisitId, json.RootElement.GetProperty("aggregateId").GetGuid());
        Assert.Null(pending.PublishedAt);
        Assert.DoesNotContain((await Store(reopened).Windows(tenant, DateOnly.FromDateTime(start.UtcDateTime), default)).Items, w => w.StartUtc == start);
    }
    [Fact]
    public async Task ConcurrentReplayAllocatesOneWalkInSequenceAndRejectsChangedPayload()
    {
        var c = Booking() with { Actor = new Actor(tenant, Guid.NewGuid(), false), Start = null };
        async Task<Visit> Run()
        {
            await using var db = Connect();
            return await Store(db).Insert(c, snapshot, default);
        }
        var visits = await Task.WhenAll(Task.Run(Run), Task.Run(Run));
        Assert.Equal(visits[0].VisitId, visits[1].VisitId);
        await using var reopened = Connect();
        var store = Store(reopened);
        Assert.Equal(1L, Assert.Single(await reopened.Visits.ToListAsync()).CheckInSequence);
        Assert.Equal(2L, (await reopened.Counters.SingleAsync()).NextSequence);
        Assert.Equal("key_reused", (await Assert.ThrowsAsync<IntakeFault>(() => store.Replay(c with { OfferingId = Guid.NewGuid() }, default))).Code);
        Assert.Equal("visit_open", (await Assert.ThrowsAsync<IntakeFault>(() => store.Insert(c with { Key = Guid.NewGuid() }, snapshot, default))).Code);
        var own = new Actor(tenant, c.CustomerId, true);
        Assert.Equal("Waiting", (await store.Read(own, null, default))!.State);
        Assert.Null(await store.Read(own with { Subject = Guid.NewGuid() }, visits[0].VisitId, default));
        Assert.Null(await store.Read(c.Actor with { Tenant = Guid.NewGuid() }, visits[0].VisitId, default));
    }
    [Fact]
    public async Task OutboxFailureRollsBackVisitSequenceHistoryAndReceipt()
    {
        await using (var db = Connect())
        {
            await db.Database.ExecuteSqlRawAsync("CREATE TRIGGER fail_outbox BEFORE INSERT ON Outbox BEGIN SELECT RAISE(ABORT, 'test'); END;");
            var c = Booking() with { Actor = new Actor(tenant, Guid.NewGuid(), false), Start = null };
            await Assert.ThrowsAsync<DbUpdateException>(() => Store(db).Insert(c, snapshot, default));
        }
        await using var reopened = Connect();
        Assert.Empty(await reopened.Visits.ToListAsync());
        Assert.Empty(await reopened.VisitHistory.ToListAsync());
        Assert.Empty(await reopened.Receipts.ToListAsync());
        Assert.Equal(1L, (await reopened.Counters.SingleAsync()).NextSequence);
    }
}
