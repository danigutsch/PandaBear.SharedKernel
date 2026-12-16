using System.Diagnostics.Metrics;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using SharedKernel.Scheduling;

namespace SharedKernel.Branding.EntityFrameworkCore;

/// <summary>Periodically reclaims old, never-referenced logos in bounded PostgreSQL batches.</summary>
internal sealed class BrandingLogoReclamationHostedService<TContext>(
    IServiceScopeFactory scopeFactory,
    TimeProvider timeProvider,
    IMeterFactory meterFactory,
    ILogger<BrandingLogoReclamationHostedService<TContext>> logger,
    BrandingStoreOptions options)
    : PollingBackgroundService(logger, "branding-logo-reclamation", options.ReclamationInterval, meterFactory)
    where TContext : DbContext
{
    private readonly BrandingLogoSql logoSql = new(options);

    /// <inheritdoc />
    protected override async ValueTask<int> ExecuteBatch(CancellationToken stoppingToken)
    {
        var scope = scopeFactory.CreateAsyncScope();
        await using var _ = scope.ConfigureAwait(false);
        var context = scope.ServiceProvider.GetRequiredService<TContext>();
        var cutoff = timeProvider.GetUtcNow() - options.OrphanGracePeriod;
        return await logoSql.Reclaim(context, cutoff, options.ReclamationBatchSize, stoppingToken).ConfigureAwait(false);
    }
}
