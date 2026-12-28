using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Turnora.Queue.Application;
using Turnora.Queue.Domain;
using Turnora.Queue.Infrastructure;
using Xunit;

namespace Turnora.Services.Tests;

public sealed class QueueFlowTests : IAsyncLifetime
{
    private sealed class Clock : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = new(2026, 8, 24, 8, 0, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private readonly Clock clock = new();
    private readonly Guid tenant = Guid.NewGuid();
    private readonly Guid other = Guid.NewGuid();
    private readonly string file = Path.Combine(Path.GetTempPath(), $"turnora-flow-{Guid.NewGuid()}.db");
    private readonly Guid offering = Guid.NewGuid();
    private readonly Guid staffId = Guid.NewGuid();
    private Actor Staff => new(tenant, staffId, false);
    private Actor Customer => new(tenant, Guid.NewGuid(), true);
    private QueueDb Open() => new(new DbContextOptionsBuilder<QueueDb>().UseSqlite(
        $"Data Source={file};Foreign Keys=True;Pooling=False;Default Timeout=1").Options);

    public async Task InitializeAsync()
    {
        await using var db = Open();
        await db.Database.MigrateAsync();
        db.Counters.AddRange(new Counter { BusinessId = tenant }, new Counter { BusinessId = other });
        await db.SaveChangesAsync();
    }
    public Task DisposeAsync()
    {
        foreach (var suffix in new[] { "", "-wal", "-shm" }) File.Delete(file + suffix);
        return Task.CompletedTask;
    }
    private async Task<Visit> Arrive(Actor customer, DateTimeOffset? window = null)
    {
        await using var db = Open();
        return await new IntakeStore(db, clock).Insert(new(window.HasValue ? customer : Staff with { Tenant = customer.Tenant },
            Guid.NewGuid(), customer.Subject, offering, window), new Snapshot("Inspection", 15, []), default);
    }
    private FlowCommand Command(FlowAction action, Visit? visit = null) =>
        new(Staff, Guid.NewGuid(), action, visit?.VisitId, visit?.Version);
    private async Task<Visit> Apply(FlowCommand command)
    {
        await using var db = Open();
        return await new IntakeStore(db, clock).Apply(command, default);
    }
    private async Task Fault(FlowCommand command, int status, string code)
    {
        var error = await Assert.ThrowsAsync<IntakeFault>(() => Apply(command));
        Assert.Equal(status, error.Status);
        Assert.Equal(code, error.Code);
    }

    [Fact]
    public async Task BookedArrivalJoinsBehindWalkInAndCommitsOneEventPerVersion()
    {
        var bookedCustomer = Customer;
        var start = clock.Now.AddHours(1);
        var booked = await Arrive(bookedCustomer, start);
        var earlier = await Arrive(Customer);
        Assert.Null(booked.TokenNumber);
        var check = Command(FlowAction.CheckIn, booked);
        await Fault(check, 409, "outside_window");
        clock.Now = start;
        var waiting = await Apply(check);
        Assert.Equal(2L, waiting.TokenNumber);
        Assert.Equal(1, waiting.AheadCount);
        Assert.Equal(15, waiting.EstimatedWaitMinutes);
        var replay = await Apply(check);
        Assert.Equal(waiting.Version, replay.Version);
        await Fault(check with { ExpectedVersion = 2 }, 409, "key_reused");
        await Fault(check with { Key = Guid.NewGuid() }, 412, "stale_version");
        var service = await Apply(Command(FlowAction.Dispatch));
        Assert.Equal(earlier.VisitId, service.VisitId);
        clock.Now = start.AddMinutes(6.5);
        await using var db = Open();
        var store = new IntakeStore(db, clock);
        Assert.Equal(9, (await store.Read(bookedCustomer, null, default))!.EstimatedWaitMinutes);
        clock.Now = start.AddMinutes(17);
        Assert.Equal(0, (await store.Read(bookedCustomer, null, default))!.EstimatedWaitMinutes);
        await Apply(Command(FlowAction.Complete, service));
        var second = await Apply(Command(FlowAction.Dispatch));
        Assert.Equal(booked.VisitId, second.VisitId);
        await Fault(Command(FlowAction.Cancel, second), 409, "illegal_transition");
        var finished = await Apply(Command(FlowAction.Complete, second));
        Assert.Equal(4, finished.Version);
        Assert.NotNull(finished.StartedAt);
        Assert.NotNull(finished.EndedAt);
        Assert.Null(await store.Read(bookedCustomer, null, default));
        Assert.Equal(2, (await store.Board(tenant, default)).ClosedToday.Length);
        var events = await db.Outbox.Where(x => x.VisitId == booked.VisitId).OrderBy(x => x.Version).ToListAsync();
        Assert.Equal(new[] { "booked", "checkedIn", "started", "completed" }, events.Select(x =>
            JsonDocument.Parse(x.Body).RootElement.GetProperty("data").GetProperty("action").GetString()));
        Assert.Equal(4, await db.VisitHistory.CountAsync(x => x.VisitId == booked.VisitId));
    }

    [Fact]
    public async Task IndependentDispatchersSelectOnlyOneAndRetryReturnsOriginalVisit()
    {
        var first = await Arrive(Customer);
        await Arrive(Customer);
        var commands = new[] { Command(FlowAction.Dispatch), Command(FlowAction.Dispatch) with { Actor = Staff with { Subject = Guid.NewGuid() } } };
        async Task<string> Run(FlowCommand c)
        {
            try { return (await Apply(c)).State; } catch (IntakeFault e) { return e.Code; }
        }
        var outcomes = await Task.WhenAll(commands.Select(c => Task.Run(() => Run(c))));
        Assert.Contains("counter_busy", outcomes);
        var winner = commands[Array.IndexOf(outcomes, "InService")];
        var repeat = await Apply(winner);
        Assert.Equal(first.VisitId, repeat.VisitId);
        Assert.Equal(2, repeat.Version);
        await using var db = Open();
        Assert.Single(await db.Visits.Where(v => v.State == "InService").ToListAsync());
        Assert.Single(await db.Outbox.Where(v => v.Version == 2).ToListAsync());
    }

    [Fact]
    public async Task CancellationReleasesWindowAndNoShowRequiresWindowEnd()
    {
        var start = clock.Now.AddHours(1);
        var actor = Customer;
        var first = await Arrive(actor, start);
        var cancel = Command(FlowAction.Cancel, first);
        await Fault(cancel with { Actor = Customer }, 404, "not_found");
        await Fault(cancel with { Actor = Staff with { Tenant = other } }, 404, "not_found");
        await Fault(Command(FlowAction.CheckIn, first) with { Actor = actor }, 403, "forbidden");
        Assert.Equal("Cancelled", (await Apply(cancel with { Actor = actor })).State);
        var second = await Arrive(actor, start);
        clock.Now = start.AddMinutes(30).AddMilliseconds(-1);
        await Fault(Command(FlowAction.NoShow, second), 409, "outside_window");
        clock.Now = start.AddMinutes(30);
        await Fault(Command(FlowAction.CheckIn, second), 409, "outside_window");
        var missed = await Apply(Command(FlowAction.NoShow, second));
        Assert.Equal("NoShow", missed.State);
        await Fault(Command(FlowAction.Cancel, missed), 409, "illegal_transition");
        Assert.Equal(1L, (await Arrive(actor)).TokenNumber);
        Assert.Equal(1L, (await Arrive(Customer with { Tenant = other })).TokenNumber);
    }

    [Fact]
    public async Task CallbackFailureLeavesOriginalVisitJournalAndReceiptIntact()
    {
        var visit = await Arrive(Customer);
        await using var db = Open();
        await db.Database.ExecuteSqlRawAsync("CREATE TRIGGER fail_flow BEFORE INSERT ON Outbox BEGIN SELECT RAISE(ABORT, 'fixture'); END;");
        await Assert.ThrowsAsync<DbUpdateException>(() => Apply(Command(FlowAction.Dispatch)));
        Assert.Equal("Waiting", (await db.Visits.SingleAsync()).State);
        Assert.Equal(1, await db.Receipts.CountAsync());
        Assert.Equal(1, await db.VisitHistory.CountAsync());
        Assert.Equal(1, await db.Outbox.CountAsync());
        Assert.Equal(visit.Version, (await db.Visits.SingleAsync()).Version);
    }

    [Fact]
    public async Task MigrationPreservesExistingPhaseFiveWaitingVisitAndSequence()
    {
        await using var db = Open();
        var visit = await Arrive(Customer);
        var migrator = db.GetService<IMigrator>();
        var initial = db.Database.GetMigrations().First();
        await migrator.MigrateAsync(initial);
        await migrator.MigrateAsync();
        var row = await db.Visits.SingleAsync();
        Assert.Equal(visit.VisitId, row.VisitId);
        Assert.Equal(1L, row.CheckInSequence);
        Assert.Null(row.StartedAt);
        Assert.Null(row.EndedAt);
        Assert.Equal(2L, (await Arrive(Customer)).TokenNumber);
    }

    [Theory]
    [InlineData("Booked", FlowAction.Dispatch)]
    [InlineData("Waiting", FlowAction.CheckIn)]
    [InlineData("Completed", FlowAction.Complete)]
    [InlineData("Cancelled", FlowAction.Dispatch)]
    [InlineData("NoShow", FlowAction.CheckIn)]
    public void DomainRejectsIllegalTransitions(string state, FlowAction action) =>
        Assert.Throws<InvalidTransition>(() => VisitFlow.Next(state, action, clock.Now, null, null));
}
