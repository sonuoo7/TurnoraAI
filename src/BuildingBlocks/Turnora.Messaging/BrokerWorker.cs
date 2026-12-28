using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Turnora.Messaging;

public sealed class BrokerStatus(BrokerSettings settings) : IHealthCheck
{
    public volatile bool Connected;
    public Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken ct) =>
        Task.FromResult(!settings.Enabled ? HealthCheckResult.Degraded("Disabled") : Connected
            ? HealthCheckResult.Healthy() : HealthCheckResult.Unhealthy("Disconnected"));
}

public abstract class BrokerWorker(BrokerSettings settings, BrokerStatus status, ILogger log) : BackgroundService
{
    protected BrokerSettings Settings => settings;
    protected abstract Task<int> Drain(BrokerSession session, CancellationToken ct);
    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        if (!settings.Enabled) return;
        await Task.Yield();
        while (!ct.IsCancellationRequested)
        {
            try
            {
                await using var session = await BrokerSession.Connect(settings, GetType().Name, ct);
                // The worker owns reconnects: recreate channel, confirms and topology as a unit.
                status.Connected = true;
                while (session.Channel.IsOpen && !ct.IsCancellationRequested)
                    if (await Drain(session, ct) == 0) await Task.Delay(settings.PollMilliseconds, ct);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { return; }
            catch (Exception e) { log.LogWarning("Messaging connection will retry after {ErrorType}", e.GetType().Name); }
            finally { status.Connected = false; }
            await Task.Delay(TimeSpan.FromSeconds(2),ct);
        }
    }
}
