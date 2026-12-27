using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Turnora.Identity.Infrastructure;

namespace Turnora.Identity.Api;

internal sealed class StoreHealth(IdentityDb db, TokenIssuer issuer) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken ct)
    {
        issuer.ValidateConfiguration();
        return await db.Database.CanConnectAsync(ct) && !(await db.Database.GetPendingMigrationsAsync(ct)).Any()
            ? HealthCheckResult.Healthy() : HealthCheckResult.Unhealthy();
    }
}
