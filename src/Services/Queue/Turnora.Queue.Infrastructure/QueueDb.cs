using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Turnora.Queue.Domain;

namespace Turnora.Queue.Infrastructure;

public sealed class Counter
{
    public Guid BusinessId { get; set; }
    public string Zone { get; set; } = "UTC";
    public string Opens { get; set; } = "09:00";
    public string Closes { get; set; } = "17:00";
    public long NextSequence { get; set; } = 1;
    public CounterCalendar Calendar() => new(TimeZoneInfo.FindSystemTimeZoneById(Zone),
        TimeOnly.ParseExact(Opens, "HH:mm"), TimeOnly.ParseExact(Closes, "HH:mm"));
}
public sealed class VisitRow
{
    public Guid BusinessId { get; set; }
    public Guid VisitId { get; set; }
    public Guid CustomerId { get; set; }
    public Guid OfferingId { get; set; }
    public required string SnapshotJson { get; set; }
    public required string State { get; set; }
    public int Version { get; set; }
    public long CreatedAt { get; set; }
    public long? ReservedStartUtc { get; set; }
    public long? ReservedEndUtc { get; set; }
    public long? CheckedInAt { get; set; }
    public long? StartedAt { get; set; }
    public long? EndedAt { get; set; }
    public long? CheckInSequence { get; set; }
}
public sealed class History
{
    public Guid BusinessId { get; set; }
    public Guid VisitId { get; set; }
    public int Version { get; set; }
    public required string Action { get; set; }
    public Guid ActorId { get; set; }
    public long OccurredAt { get; set; }
}
public sealed class PendingEvent
{
    public Guid EventId { get; set; }
    public Guid BusinessId { get; set; }
    public Guid VisitId { get; set; }
    public int Version { get; set; }
    public required string Body { get; set; }
    public string? TraceParent { get; set; }
    public string? TraceState { get; set; }
    public int Attempts { get; set; }
    public long NextAttemptAt { get; set; }
    public long? PublishedAt { get; set; }
}
public sealed class CommandReceipt
{
    public Guid BusinessId { get; set; }
    public Guid ActorId { get; set; }
    public Guid Key { get; set; }
    public required string Operation { get; set; }
    public required string Fingerprint { get; set; }
    public required string Body { get; set; }
    public required string ETag { get; set; }
    public int Status { get; set; }
    public long CreatedAt { get; set; }
}

public sealed class QueueDb(DbContextOptions<QueueDb> options) : DbContext(options)
{
    public DbSet<Counter> Counters => Set<Counter>();
    public DbSet<VisitRow> Visits => Set<VisitRow>();
    public DbSet<CommandReceipt> Receipts => Set<CommandReceipt>();
    public DbSet<History> VisitHistory => Set<History>();
    public DbSet<PendingEvent> Outbox => Set<PendingEvent>();
    protected override void OnModelCreating(ModelBuilder model)
    {
        model.Entity<Counter>().HasKey(x => x.BusinessId);
        var visits = model.Entity<VisitRow>();
        visits.HasKey(x => new { x.BusinessId, x.VisitId });
        visits.HasOne<Counter>().WithMany().HasForeignKey(x => x.BusinessId);
        visits.Property(x => x.Version).IsConcurrencyToken();
        visits.HasIndex(x => new { x.BusinessId, x.CustomerId }).IsUnique().HasFilter("State IN ('Booked','Waiting','InService')");
        visits.HasIndex(x => new { x.BusinessId, x.ReservedStartUtc }).IsUnique().HasFilter("ReservedStartUtc IS NOT NULL AND State <> 'Cancelled'");
        visits.HasIndex(x => new { x.BusinessId, x.CheckInSequence }).IsUnique().HasFilter("CheckInSequence IS NOT NULL");
        visits.HasIndex(x => new { x.BusinessId, x.State, x.CheckInSequence });
        visits.HasIndex(x => x.BusinessId).IsUnique().HasFilter("State = 'InService'");
        visits.ToTable(t => t.HasCheckConstraint("CK_VisitVersion", "Version >= 1"));
        model.Entity<CommandReceipt>().HasKey(x => new { x.BusinessId, x.ActorId, x.Operation, x.Key });
        model.Entity<CommandReceipt>().HasOne<Counter>().WithMany().HasForeignKey(x => x.BusinessId);
        var history = model.Entity<History>();
        history.HasKey(x => new { x.BusinessId, x.VisitId, x.Version });
        history.HasOne<VisitRow>().WithMany().HasForeignKey(x => new { x.BusinessId, x.VisitId });
        var events = model.Entity<PendingEvent>();
        events.HasKey(x => x.EventId);
        events.HasIndex(x => new { x.BusinessId, x.VisitId, x.Version }).IsUnique();
        events.HasOne<VisitRow>().WithMany().HasForeignKey(x => new { x.BusinessId, x.VisitId });
        events.HasIndex(x => new { x.NextAttemptAt, x.EventId }).HasFilter("PublishedAt IS NULL");
    }
}
public sealed class QueueDesignFactory : IDesignTimeDbContextFactory<QueueDb>
{
    public QueueDb CreateDbContext(string[] args) => new(new DbContextOptionsBuilder<QueueDb>().UseSqlite("Data Source=queue.db").Options);
}
