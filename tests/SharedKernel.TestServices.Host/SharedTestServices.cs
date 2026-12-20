using System.Diagnostics.CodeAnalysis;
using Aspire.Hosting.Testing;
using SharedKernel.Aspire.Hosting.Forgejo.Testing;
using SharedKernel.CodeAnalysis;
using SharedKernel.ServiceRecovery.Testing;
using SharedKernel.SiteAppHost.Testing;
using SharedKernel.Aspire.Hosting.Umami.Testing;
using SharedKernel.IntegrationTesting;
using SharedKernel.Npgsql.Testing;
using SharedKernel.Redis.Testing;

namespace SharedKernel.TestServices.Host;

/// <summary>
/// Composes and starts every service that the test assemblies of this repository share, once: the PostgreSQL server, the Redis server,
/// and Umami with its test website, which keeps its data in a database of its own on the PostgreSQL server. Each service is composed by the helper that its borrowing
/// fixtures use, so the host and the fixtures cannot drift apart.
/// </summary>
internal static class SharedTestServices
{
    /// <summary>Gets the environment variables that the host hands over, in the order of its ready file and of the CI configuration.</summary>
    public static IReadOnlyList<string> Variables { get; } = [PostgreSqlTestServer.ConnectionStringVariable, RedisTestServer.ConnectionStringVariable, UmamiTestWebsite.ConnectionStringVariable, ForgejoRecovery.ConnectionVariable, SiteRecoveryTrial.ConnectionVariable, SyncthingTrial.ConnectionVariable];

    /// <summary>Adds the selected services and their dependencies, and returns the required health checks.</summary>
    /// <param name="builder">The builder.</param>
    /// <param name="variables">The selected output variables.</param>
    /// <param name="topology">The fixture that owns the recovery volumes for this run.</param>
    /// <returns>The resources that must be healthy before handover.</returns>
    public static List<string> Add(IDistributedApplicationBuilder builder, IReadOnlyList<string> variables, ForgejoTopology? topology = null)
    {
        if (variables.Count == 0 || variables.Any(variable => !Variables.Contains(variable, StringComparer.Ordinal))
            || variables.Distinct(StringComparer.Ordinal).Count() != variables.Count)
        {
            throw new ArgumentException("Expected distinct names of supported service outputs.", nameof(variables));
        }

        List<string> healthy = [];
        var umami = variables.Contains(UmamiTestWebsite.ConnectionStringVariable, StringComparer.Ordinal);
        var forgejo = variables.Contains(ForgejoRecovery.ConnectionVariable, StringComparer.Ordinal);
        if (forgejo || umami || variables.Contains(PostgreSqlTestServer.ConnectionStringVariable, StringComparer.Ordinal))
        {
            var postgres = PostgreSqlTestServer.Add(builder);
            healthy.Add(postgres.Resource.Name);
            if (forgejo)
            {
                (topology ?? new ForgejoTopology()).Add(builder, postgres);
                healthy.AddRange(["original", "restored-db"]);
            }

            if (umami)
            {
                _ = UmamiTestWebsite.Add(builder, postgres);
            }
        }

        if (variables.Contains(RedisTestServer.ConnectionStringVariable, StringComparer.Ordinal))
        {
            healthy.Add(RedisTestServer.Add(builder).Resource.Name);
        }

        return healthy;
    }

    /// <summary>Names the containers that <paramref name="builder"/> composes, which are the ones the application starts.</summary>
    /// <param name="builder">The builder, after <see cref="Add"/>.</param>
    /// <returns>The container names in name order.</returns>
    public static IReadOnlyList<string> Containers(IDistributedApplicationBuilder builder) =>
        [.. builder.Resources.OfType<ContainerResource>().Select(static container => container.Name).Order(StringComparer.Ordinal)];

    /// <summary>
    /// Starts the services and waits for them. The PostgreSQL and Redis servers must start, or the start fails; Umami waits for its database on that
    /// server, and when it does not start, <paramref name="error"/> says why and its variable carries <see cref="UmamiTestWebsite.Unavailable"/>,
    /// so the tests that borrow PostgreSQL still run and only the tests that borrow Umami fail.
    /// </summary>
    /// <param name="builder">
    /// A testing builder that was created from an assembly that references Aspire.Hosting.AppHost, on the synchronous call path of this call,
    /// because Aspire finds its DCP metadata by walking the call stack.
    /// </param>
    /// <param name="variables">The selected output variables to hand to the test process.</param>
    /// <param name="error">Receives the report when Umami does not start.</param>
    /// <param name="ct">Cancels the start.</param>
    /// <returns>The started services. Disposing them stops every container.</returns>
    [SuppressMessage(RuleCategories.Reliability, RuleIds.CA2000, Justification = "The returned service owner disposes the recovery volumes after stopping Aspire. The failure path calls the same cleanup.")]
    public static async Task<StartedTestServices> Start(IDistributedApplicationTestingBuilder builder, IReadOnlyList<string> variables, TextWriter error, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(builder);
        var recovery = variables.Contains(ForgejoRecovery.ConnectionVariable, StringComparer.Ordinal) ? new ForgejoRecovery() : null;
        var sites = variables.Contains(SiteRecoveryTrial.ConnectionVariable, StringComparer.Ordinal) ? new SiteRecoveryTrial() : null;
        var sync = variables.Contains(SyncthingTrial.ConnectionVariable, StringComparer.Ordinal) ? new SyncthingTrial() : null;
        AspireTestApplication? app = null;
        try
        {
            var healthy = Add(builder, variables, recovery?.Topology);
            var containers = Containers(builder);
            if (recovery is not null)
            {
                await recovery.Prepare(ct).ConfigureAwait(false);
            }

            var siteHandover = sites is null ? null : await sites.Prepare(ct).ConfigureAwait(false);
            var syncHandover = sync is null ? null : await sync.Prepare(ct).ConfigureAwait(false);
            if (containers.Count > 0)
            {
                app = await AspireTestApplication.Start(builder, healthy, resourceStartupTimeout: null, ct).ConfigureAwait(false);
            }

            List<(string Variable, string Value)> values = [];
            foreach (var variable in variables)
            {
                var value = variable switch
                {
                    PostgreSqlTestServer.ConnectionStringVariable => await app!.GetConnectionString(PostgreSqlTestServer.ResourceName, ct).ConfigureAwait(false),
                    RedisTestServer.ConnectionStringVariable => await app!.GetConnectionString(RedisTestServer.ResourceName, ct).ConfigureAwait(false),
                    SyncthingTrial.ConnectionVariable => syncHandover!,
                    SiteRecoveryTrial.ConnectionVariable => siteHandover!,
                    ForgejoRecovery.ConnectionVariable => await recovery!.Restore(app!, ct).ConfigureAwait(false),
                    _ => await UmamiTestWebsite.HandOver(app!, error, ct).ConfigureAwait(false),
                };
                values.Add((variable, value));
            }

            return new StartedTestServices(values, async () => await Stop(app, recovery, sites, sync)) { Containers = [.. containers, .. sites?.Containers ?? [], .. sync is null ? [] : SyncthingTrial.Containers] };
        }
        catch (Exception startFailure)
        {
            try
            {
                await Stop(app, recovery, sites, sync).ConfigureAwait(false);
            }
            catch (Exception cleanupFailure)
            {
                throw new AggregateException("The test services did not start, and stopping them failed too.", startFailure, cleanupFailure);
            }

            throw;
        }
    }

    private static async ValueTask Stop(params IAsyncDisposable?[] resources)
    {
        try
        {
            if (resources[0] is { } resource)
            {
                await resource.DisposeAsync().ConfigureAwait(false);
            }
        }
        finally
        {
            if (resources.Length > 1)
            {
                await Stop(resources[1..]).ConfigureAwait(false);
            }
        }
    }
}
