using System.Diagnostics;
using Turnora.Observability;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Turnora.Messaging;
using Turnora.Queue.Infrastructure;

namespace Turnora.Queue.Api;

public sealed class OutboxPublisher(BrokerSettings settings, BrokerStatus status, IServiceScopeFactory scopes,
    ILogger<OutboxPublisher> log) : BrokerWorker(settings, status, log)
{
    protected override Task<int> Drain(BrokerSession session, CancellationToken ct) => PublishDue(session, ct);

    public async Task<int> PublishDue(IConfirmedPublisher publisher, CancellationToken ct)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<QueueDb>();
        var now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        var batch = await db.Outbox.AsNoTracking().Where(x => x.PublishedAt == null && x.NextAttemptAt <= now)
            .OrderBy(x => x.NextAttemptAt).ThenBy(x => x.EventId).Take(Settings.BatchSize).ToListAsync(ct);
        foreach (var row in batch)
        {
            // A bounded lease fences completion and expires after an interrupted network send.
            var lease = DateTimeOffset.UtcNow.AddSeconds(45).ToUnixTimeMilliseconds();
            var pending = db.Outbox.Where(x => x.EventId == row.EventId && x.PublishedAt == null);
            var claimed = await pending.Where(x => x.NextAttemptAt == row.NextAttemptAt && x.Attempts == row.Attempts)
                .ExecuteUpdateAsync(u => u.SetProperty(x => x.NextAttemptAt, lease).SetProperty(x => x.Attempts, x => x.Attempts + 1), ct);
            if (claimed == 0) continue;
            var owned = pending.Where(x => x.NextAttemptAt == lease && x.Attempts == row.Attempts + 1);
            try
            {
                using var publish = Telemetry.Message("visit.publish",ActivityKind.Producer,row.TraceParent,Settings.RoutingKey);
                var headers = new Dictionary<string,object?>();
                if ((publish?.Id ?? row.TraceParent) is { } parent) headers["traceparent"] = parent;
                if (row.Attempts > 0) Telemetry.Retries.Add(1, new KeyValuePair<string,object?>("stage","publish"));
                var start = Stopwatch.GetTimestamp();
                await publisher.Send(Settings.Exchange, Settings.RoutingKey, Encoding.UTF8.GetBytes(row.Body), row.EventId.ToString(), headers, ct);
                Telemetry.Processing.Record(Stopwatch.GetElapsedTime(start).TotalSeconds,new KeyValuePair<string,object?>("stage","publish"));
                var confirmed = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
                await owned.ExecuteUpdateAsync(u => u.SetProperty(x => x.PublishedAt, confirmed),ct);
                log.LogInformation("Outbox confirmed {Operation} attempt {Attempt}", "visit.publish", row.Attempts + 1);
            }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            {
                var retry = DateTimeOffset.UtcNow.AddSeconds(Math.Min(60, 1 << Math.Min(row.Attempts,6))).ToUnixTimeMilliseconds();
                await owned.ExecuteUpdateAsync(u => u.SetProperty(x => x.NextAttemptAt, retry),ct);
                log.LogWarning("Retrying {Operation} after {ErrorType}", "visit.publish", ex.GetType().Name);
                throw;
            }
        }
        return batch.Count;
    }
}
