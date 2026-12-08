using Aspire.Hosting.Testing;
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
    internal static IReadOnlyList<string> Variables { get; } = [PostgreSqlTestServer.ConnectionStringVariable, RedisTestServer.ConnectionStringVariable, UmamiTestWebsite.ConnectionStringVariable];

    /// <summary>Adds the selected services and their dependencies, and returns the required health checks.</summary>
    /// <param name="builder">The builder.</param>
    /// <param name="variables">The selected output variables.</param>
    /// <returns>The resources that must be healthy before handover.</returns>
    internal static List<string> Add(IDistributedApplicationBuilder builder, IReadOnlyList<string> variables)
    {
        if (variables.Count == 0 || variables.Any(variable => !Variables.Contains(variable, StringComparer.Ordinal))
            || variables.Distinct(StringComparer.Ordinal).Count() != variables.Count)
        {
            throw new ArgumentException("Expected distinct names of supported service outputs.", nameof(variables));
        }

        List<string> healthy = [];
        var umami = variables.Contains(UmamiTestWebsite.ConnectionStringVariable, StringComparer.Ordinal);
        if (umami || variables.Contains(PostgreSqlTestServer.ConnectionStringVariable, StringComparer.Ordinal))
        {
            var postgres = PostgreSqlTestServer.Add(builder);
            healthy.Add(postgres.Resource.Name);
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
    internal static IReadOnlyList<string> Containers(IDistributedApplicationBuilder builder) =>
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
    internal static async Task<StartedTestServices> Start(IDistributedApplicationTestingBuilder builder, IReadOnlyList<string> variables, TextWriter error, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(builder);
        var healthy = Add(builder, variables);
        var containers = Containers(builder);
        var app = await AspireTestApplication.Start(builder, healthy, resourceStartupTimeout: null, ct).ConfigureAwait(false);
        try
        {
            List<(string Variable, string Value)> values = [];
            foreach (var variable in variables)
            {
                var value = variable switch
                {
                    PostgreSqlTestServer.ConnectionStringVariable => await app.GetConnectionString(PostgreSqlTestServer.ResourceName, ct).ConfigureAwait(false),
                    RedisTestServer.ConnectionStringVariable => await app.GetConnectionString(RedisTestServer.ResourceName, ct).ConfigureAwait(false),
                    _ => await UmamiTestWebsite.HandOver(app, error, ct).ConfigureAwait(false),
                };
                values.Add((variable, value));
            }

            return new StartedTestServices(values, app.DisposeAsync) { Containers = containers };
        }
        catch (Exception startFailure)
        {
            try
            {
                await app.DisposeAsync().ConfigureAwait(false);
            }
            catch (Exception cleanupFailure)
            {
                throw new AggregateException("The test services did not start, and stopping them failed too.", startFailure, cleanupFailure);
            }

            throw;
        }
    }
}
