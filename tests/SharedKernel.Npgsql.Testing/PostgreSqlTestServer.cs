using Aspire.Hosting;
using Aspire.Hosting.ApplicationModel;
using Aspire.Hosting.Testing;
using Npgsql;
using SharedKernel.IntegrationTesting;

namespace SharedKernel.Npgsql.Testing;

/// <summary>
/// Knows how the PostgreSQL test server that several test assemblies share is composed, borrowed from the process that
/// owns it, and started. The assembly fixtures and the owner host call it, so they cannot drift apart.
/// </summary>
internal static class PostgreSqlTestServer
{
    /// <summary>Names the environment variable that carries the connection string of a server another process owns.</summary>
    internal const string ConnectionStringVariable = "SHAREDKERNEL_TESTING_POSTGRESQL_CONNECTION_STRING";

    /// <summary>The name of the PostgreSQL server resource.</summary>
    internal const string ResourceName = "postgres";

    /// <summary>Reads the connection string of a server that another process owns.</summary>
    /// <param name="readEnvironment">Reads an environment variable; returns <see langword="null"/> when it is not set.</param>
    /// <returns>
    /// The connection string without surrounding whitespace, or <see langword="null"/> when the variable is not set or
    /// blank, which means that the caller starts a server of its own on demand.
    /// </returns>
    /// <exception cref="InvalidOperationException">
    /// Thrown when the variable is set but is not a PostgreSQL connection string with a host. A set variable always
    /// borrows or fails; it never falls back to an owned server, which would hide a broken owner and start a second
    /// container. The message names the variable and never repeats its value, which carries the owner's password.
    /// </exception>
    internal static string? Borrowed(Func<string, string?> readEnvironment)
    {
        var value = readEnvironment(ConnectionStringVariable)?.Trim();
        if (string.IsNullOrEmpty(value))
        {
            return null;
        }

        return HasHost(value)
            ? value
            : throw new InvalidOperationException($"The environment variable {ConnectionStringVariable} does not contain a PostgreSQL connection string with a host.");
    }

    /// <summary>Opens and closes one connection to a server that another process owns, so that a server that does not answer is found out once.</summary>
    /// <param name="borrowed">The connection string that <see cref="Borrowed"/> returned.</param>
    /// <param name="ct">Cancels the attempt; the connection timeout in <paramref name="borrowed"/>, 15 seconds by default, bounds it.</param>
    /// <exception cref="NpgsqlException">
    /// Thrown when the server refuses the connection, does not answer within the connection timeout, or rejects the
    /// credentials. Neither the message nor the inner exceptions repeat the password.
    /// </exception>
    internal static async Task Reach(string borrowed, CancellationToken ct)
    {
        var administrative = new NpgsqlConnectionStringBuilder(borrowed) { Database = "postgres" }.ConnectionString;
        await using var dataSource = NpgsqlDataSource.Create(administrative);
        await using var connection = await dataSource.OpenConnectionAsync(ct).ConfigureAwait(false);
    }

    /// <summary>Composes the server on <paramref name="builder"/>, starts it and waits until it is healthy.</summary>
    /// <param name="builder">
    /// A testing builder that was created from an assembly that references Aspire.Hosting.AppHost, on the synchronous call
    /// path of this call, because Aspire finds its DCP metadata by walking the call stack.
    /// </param>
    /// <param name="ct">Cancels the start; a timeout of its own bounds the startup.</param>
    /// <returns>The started server. Disposing it stops the container.</returns>
    internal static async Task<StartedPostgreSqlTestServer> Start(IDistributedApplicationTestingBuilder builder, CancellationToken ct)
    {
        _ = Add(builder);

        var app = await AspireTestApplication.Start(builder, [ResourceName], resourceStartupTimeout: null, ct).ConfigureAwait(false);
        try
        {
            var connectionString = await app.GetConnectionString(ResourceName, ct).ConfigureAwait(false);
            return new StartedPostgreSqlTestServer(connectionString, app.DisposeAsync);
        }
        catch (Exception initializationFailure)
        {
            await PostgreSqlTestCleanup.Run(initializationFailure, app.DisposeAsync).ConfigureAwait(false);
            throw;
        }
    }

    /// <summary>Adds the server to <paramref name="builder"/>, so an owner can start it together with services that keep their data on it.</summary>
    /// <param name="builder">The builder.</param>
    /// <returns>The server resource builder.</returns>
    internal static IResourceBuilder<PostgresServerResource> Add(IDistributedApplicationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        return builder.AddPostgres(ResourceName);
    }

    private static bool HasHost(string connectionString)
    {
        try
        {
            return !string.IsNullOrEmpty(new NpgsqlConnectionStringBuilder(connectionString).Host);
        }
        catch (ArgumentException)
        {
            // The parser's message may repeat a part of the value, so it is dropped rather than wrapped.
            return false;
        }
    }
}
