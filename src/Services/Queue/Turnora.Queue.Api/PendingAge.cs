using Microsoft.EntityFrameworkCore;
using Turnora.Observability;
using Turnora.Queue.Infrastructure;

namespace Turnora.Queue.Api;

internal sealed class PendingAge(IServiceScopeFactory scopes, ILogger<PendingAge> log) : BackgroundService
{
    public static async Task<long> Seconds(QueueDb db, CancellationToken ct)
    {
        var oldest = await (from pending in db.Outbox
                            where pending.PublishedAt == null
                            join history in db.VisitHistory
                              on new { pending.BusinessId, pending.VisitId, pending.Version }
                              equals new { history.BusinessId, history.VisitId, history.Version }
                            select (long?)history.OccurredAt).MinAsync(ct);
        var now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        return oldest.HasValue ? Math.Max(0, now - oldest.Value) / 1000 : 0;
    }

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        var age = Telemetry.Metrics.CreateGauge<long>("turnora.outbox.oldest.age", "s");
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(5));
        while (await timer.WaitForNextTickAsync(ct))
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                age.Record(await Seconds(scope.ServiceProvider.GetRequiredService<QueueDb>(),ct));
            }
            catch (Exception e) when (!ct.IsCancellationRequested)
            {
                log.LogWarning("Outbox age unavailable after {ErrorType}",e.GetType().Name);
            }
        }
    }
}
