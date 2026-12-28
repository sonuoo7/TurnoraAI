using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Turnora.Contracts;

namespace Turnora.Notification.Api;

public sealed class Notice
{
    public required string NoticeId { get; set; }
    public Guid BusinessId { get; set; }
    public Guid CustomerId { get; set; }
    public Guid VisitId { get; set; }
    public int VisitVersion { get; set; }
    public required string State { get; set; }
    public long OccurredAt { get; set; }
    public long ReceivedAt { get; set; }
}
public sealed class InboxRecord
{
    public required string Consumer { get; set; }
    public Guid EventId { get; set; }
    public long ReceivedAt { get; set; }
}
public sealed class NoticeDb(DbContextOptions<NoticeDb> options) : DbContext(options)
{
    public DbSet<Notice> Notices => Set<Notice>();
    public DbSet<InboxRecord> Inbox => Set<InboxRecord>();
    protected override void OnModelCreating(ModelBuilder m)
    {
        m.Entity<Notice>().HasKey(n => n.NoticeId);
        m.Entity<Notice>().HasIndex(n => new { n.BusinessId, n.CustomerId, n.ReceivedAt, n.NoticeId });
        m.Entity<InboxRecord>().HasKey(i => new { i.Consumer, i.EventId });
    }
    public async Task<bool> Record(VisitChanged e, CancellationToken ct)
    {
        await using var tx = await Database.BeginTransactionAsync(ct);
        const string consumer = "notification.visit.v1";
        if (await Inbox.AnyAsync(i => i.Consumer == consumer && i.EventId == e.EventId,ct)) return false;
        var now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        Inbox.Add(new() { Consumer = consumer, EventId = e.EventId, ReceivedAt = now });
        Notices.Add(new() { NoticeId = e.EventId.ToString("D"), BusinessId = e.BusinessId, CustomerId = e.Data.CustomerId,
            VisitId = e.AggregateId, VisitVersion = e.AggregateVersion, State = e.Data.State,
            OccurredAt = e.OccurredAt.ToUnixTimeMilliseconds(), ReceivedAt = now });
        await SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return true;
    }
}
public sealed class NoticeDesignFactory : IDesignTimeDbContextFactory<NoticeDb>
{
    public NoticeDb CreateDbContext(string[] args) => new(new DbContextOptionsBuilder<NoticeDb>().UseSqlite("Data Source=notification.db").Options);
}
public sealed record NoticeItem(string NoticeId, Guid VisitId, int VisitVersion, string State, DateTimeOffset OccurredAt);
public sealed record NoticePage(NoticeItem[] Items, string? NextCursor);
public sealed record NoticeCursor(long Time, string Id);

public sealed class NoticeQuery(NoticeDb db, IDataProtectionProvider protection)
{
    public async Task<NoticePage> List(Guid tenant, Guid customer, int limit, string? cursor, CancellationToken ct)
    {
        var protector = protection.CreateProtector("turnora.notices.v1",tenant.ToString(),customer.ToString());
        var rows = db.Notices.AsNoTracking().Where(n => n.BusinessId == tenant && n.CustomerId == customer);
        if (cursor != null)
        {
            var after = JsonSerializer.Deserialize<NoticeCursor>(protector.Unprotect(cursor))!;
            rows = rows.Where(n => n.ReceivedAt < after.Time || n.ReceivedAt == after.Time && n.NoticeId.CompareTo(after.Id) < 0);
        }
        var page = await rows.OrderByDescending(n => n.ReceivedAt).ThenByDescending(n => n.NoticeId).Take(limit+1).ToListAsync(ct);
        var items = page.Take(limit).Select(n => new NoticeItem(n.NoticeId,n.VisitId,n.VisitVersion,n.State,DateTimeOffset.FromUnixTimeMilliseconds(n.OccurredAt))).ToArray();
        return new(items, page.Count > limit ? protector.Protect(JsonSerializer.Serialize(new NoticeCursor(page[limit-1].ReceivedAt,page[limit-1].NoticeId))) : null);
    }
}
