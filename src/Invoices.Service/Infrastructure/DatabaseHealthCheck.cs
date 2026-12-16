using Invoices.Service.Data;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace Invoices.Service.Infrastructure;

public sealed class DatabaseHealthCheck(BillingDbContext db) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        return await db.Database.CanConnectAsync(cancellationToken)
            ? HealthCheckResult.Healthy()
            : HealthCheckResult.Unhealthy("Database is not reachable.");
    }
}
