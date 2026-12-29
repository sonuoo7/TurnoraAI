using Microsoft.Extensions.Diagnostics.HealthChecks;
using Turnora.Observability;

namespace Turnora.Notification.Api;

internal sealed class NoticeHealth(NoticeDb db) : IHealthCheck
{
    public Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken ct) =>
        StoreProbe<NoticeDb>.Check(db, ct);
}
