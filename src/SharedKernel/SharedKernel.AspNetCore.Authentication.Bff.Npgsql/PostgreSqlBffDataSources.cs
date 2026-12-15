using Npgsql;

namespace SharedKernel.AspNetCore.Authentication.Bff.Npgsql;

/// <summary>Creates the data sources that the BFF coordination uses, each named for pool metrics.</summary>
public static class PostgreSqlBffDataSources
{
    private const int CancellationTimeoutMilliseconds = 1000;

    /// <summary>Creates the data source of the session lock. Each held lock keeps one of its connections.</summary>
    /// <param name="connectionString">The security database connection string.</param>
    /// <param name="name">The data source name.</param>
    /// <returns>The data source, which the caller disposes.</returns>
    /// <exception cref="ArgumentException">An argument is blank.</exception>
    public static NpgsqlDataSource CreateAdvisoryLock(string connectionString, string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionString);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);

        return new NpgsqlDataSourceBuilder(connectionString) { Name = name }.Build();
    }

    /// <summary>
    /// Creates the data source of the conditional token cache mutations. It is separate from the lock data source because a refresh
    /// holds a lock connection while it replaces a cache entry. Commands and connects time out after <paramref name="timeout"/>, and
    /// the connection never logs parameter values or error details, which can carry protected token material.
    /// </summary>
    /// <param name="connectionString">The security database connection string.</param>
    /// <param name="name">The data source name.</param>
    /// <param name="timeout">The connect and command timeout, at least one second.</param>
    /// <returns>The data source, which the caller disposes.</returns>
    /// <exception cref="ArgumentException">A string argument is blank.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="timeout"/> is shorter than one second.</exception>
    public static NpgsqlDataSource CreateTokenCache(string connectionString, string name, TimeSpan timeout)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionString);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentOutOfRangeException.ThrowIfLessThan(timeout, TimeSpan.FromSeconds(1));

        var builder = new NpgsqlDataSourceBuilder(connectionString) { Name = name };
        var seconds = (int)Math.Ceiling(timeout.TotalSeconds);
        builder.ConnectionStringBuilder.Timeout = seconds;
        builder.ConnectionStringBuilder.CommandTimeout = seconds;
        builder.ConnectionStringBuilder.CancellationTimeout = CancellationTimeoutMilliseconds;
        builder.ConnectionStringBuilder.IncludeErrorDetail = false;
        builder.ConnectionStringBuilder.LogParameters = false;
        return builder.Build();
    }
}
