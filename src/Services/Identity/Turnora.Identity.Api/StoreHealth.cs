using Turnora.Observability;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Turnora.Identity.Infrastructure;

namespace Turnora.Identity.Api;

internal sealed class StoreHealth(IdentityDb db, TokenIssuer issuer) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken ct)
    {
        issuer.ValidateConfiguration();
        return await StoreProbe<IdentityDb>.Check(db,ct);
    }
}
