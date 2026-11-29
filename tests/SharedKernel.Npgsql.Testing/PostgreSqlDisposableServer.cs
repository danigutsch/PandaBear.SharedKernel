using Aspire.Hosting;
using Aspire.Hosting.ApplicationModel;

namespace SharedKernel.Npgsql.Testing;

/// <summary>
/// Runs a PostgreSQL test server that is thrown away after the run without durability. Every leased database's <c>DROP DATABASE</c>
/// forces and waits for an immediate checkpoint, and on a durable server those checkpoints can dominate a test run.
/// </summary>
/// <remarks>
/// Use it only for a server whose data is discarded: after a crash, a server without <c>fsync</c> and full page writes can lose or corrupt
/// committed data. See <see href="https://www.postgresql.org/docs/current/non-durability.html">PostgreSQL non-durable settings</see>.
/// </remarks>
public static class PostgreSqlDisposableServer
{
    /// <summary>
    /// Gets the <c>postgres</c> server arguments that turn off <c>fsync</c>, <c>synchronous_commit</c> and <c>full_page_writes</c>, as
    /// <c>-c name=value</c> pairs for the server command or a container that passes its arguments to it.
    /// </summary>
    public static IReadOnlyList<string> NonDurableArguments { get; } =
        Array.AsReadOnly(["-c", "fsync=off", "-c", "synchronous_commit=off", "-c", "full_page_writes=off"]);

    /// <summary>Starts the server container with <see cref="NonDurableArguments"/>; only for a server that is thrown away.</summary>
    /// <param name="server">The PostgreSQL server resource.</param>
    /// <returns>The same resource builder.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="server"/> is <see langword="null"/>.</exception>
    public static IResourceBuilder<PostgresServerResource> WithoutDurability(this IResourceBuilder<PostgresServerResource> server)
    {
        ArgumentNullException.ThrowIfNull(server);
        return server.WithArgs([.. NonDurableArguments]);
    }
}
