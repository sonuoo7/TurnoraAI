using System.Diagnostics;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace Turnora.Observability;

public sealed class StoreProbe<T>(T store) : IHealthCheck where T : DbContext
{
    public static async Task<HealthCheckResult> Check(T db, CancellationToken ct)
    {
        if (!await db.Database.CanConnectAsync(ct)) return HealthCheckResult.Unhealthy("unreachable");
        if ((await db.Database.GetPendingMigrationsAsync(ct)).Any()) return HealthCheckResult.Unhealthy("migration_pending");
        await db.Database.ExecuteSqlRawAsync("SELECT 1",ct);
        return HealthCheckResult.Healthy();
    }

    public Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken ct) => Check(store,ct);
}
