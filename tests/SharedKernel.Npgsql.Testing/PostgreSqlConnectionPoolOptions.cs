using System.Globalization;
using Npgsql;

namespace SharedKernel.Npgsql.Testing;

/// <summary>
/// Bounds and names the Npgsql connection pool that a connection string asks for. Each option that is not set keeps the value of the
/// connection string, and with it Npgsql's default.
/// </summary>
/// <remarks>
/// Pass the options to <see cref="PostgreSqlTestDatabasePool"/> to bound the pools of every leased database, or apply them with
/// <see cref="ApplyTo"/> to the connection string an application under test receives. The worst case of server connections is the sum
/// of <see cref="MaximumPoolSize"/> over every pool that can be open at once; keep it, with the administrative connections that create
/// and drop databases, below the server's <c>max_connections</c>.
/// </remarks>
public sealed record PostgreSqlConnectionPoolOptions
{
    private readonly int? _maximumPoolSize;
    private readonly TimeSpan? _connectionIdleLifetime;
    private readonly TimeSpan? _connectionPruningInterval;
    private readonly string? _applicationName;

    /// <summary>Gets the largest number of connections the pool opens (Npgsql <c>Maximum Pool Size</c>, 100 by default).</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is less than one.</exception>
    public int? MaximumPoolSize
    {
        get => _maximumPoolSize;
        init => _maximumPoolSize = value is null or > 0 ? value : throw new ArgumentOutOfRangeException(nameof(value), value, "The maximum pool size must be at least one.");
    }

    /// <summary>
    /// Gets how long a connection stays idle in the pool before it may be closed (Npgsql <c>Connection Idle Lifetime</c>, 300 seconds by
    /// default). It must not be shorter than the pruning interval.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not a positive whole number of seconds.</exception>
    public TimeSpan? ConnectionIdleLifetime
    {
        get => _connectionIdleLifetime;
        init => _connectionIdleLifetime = WholeSeconds(value);
    }

    /// <summary>Gets how often the pool closes idle connections (Npgsql <c>Connection Pruning Interval</c>, 10 seconds by default).</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not a positive whole number of seconds.</exception>
    public TimeSpan? ConnectionPruningInterval
    {
        get => _connectionPruningInterval;
        init => _connectionPruningInterval = WholeSeconds(value);
    }

    /// <summary>Gets the name the connections report to the server, which <c>pg_stat_activity.application_name</c> shows.</summary>
    /// <exception cref="ArgumentException">The value is empty or white space.</exception>
    public string? ApplicationName
    {
        get => _applicationName;
        init
        {
            if (value is not null)
            {
                ArgumentException.ThrowIfNullOrWhiteSpace(value);
            }

            _applicationName = value;
        }
    }

    /// <summary>Returns the connection string with the options that are set.</summary>
    /// <param name="connectionString">A PostgreSQL connection string, such as a server's or a leased database's.</param>
    /// <returns>The same connection string with the bounded and named pool.</returns>
    /// <exception cref="ArgumentException">
    /// <paramref name="connectionString"/> is blank or not a connection string, or the resulting idle lifetime is shorter than the resulting
    /// pruning interval, which Npgsql refuses. The message never repeats the connection string.
    /// </exception>
    public string ApplyTo(string connectionString)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionString);
        var builder = Parse(connectionString);
        if (MaximumPoolSize is { } size)
        {
            builder.MaxPoolSize = size;
        }

        if (ConnectionIdleLifetime is { } idle)
        {
            builder.ConnectionIdleLifetime = (int)idle.TotalSeconds;
        }

        if (ConnectionPruningInterval is { } pruning)
        {
            builder.ConnectionPruningInterval = (int)pruning.TotalSeconds;
        }

        if (ApplicationName is { } name)
        {
            builder.ApplicationName = name;
        }

        if (builder.ConnectionIdleLifetime < builder.ConnectionPruningInterval)
        {
            throw new ArgumentException(string.Create(
                CultureInfo.InvariantCulture,
                $"The connection idle lifetime ({builder.ConnectionIdleLifetime} s) must not be shorter than the pruning interval ({builder.ConnectionPruningInterval} s)."),
                nameof(connectionString));
        }

        if (builder.MaxPoolSize < builder.MinPoolSize)
        {
            throw new ArgumentException(string.Create(
                CultureInfo.InvariantCulture,
                $"The maximum pool size ({builder.MaxPoolSize}) must not be below the minimum pool size ({builder.MinPoolSize})."),
                nameof(connectionString));
        }

        return builder.ConnectionString;
    }

    private static NpgsqlConnectionStringBuilder Parse(string connectionString)
    {
        try
        {
            return new NpgsqlConnectionStringBuilder(connectionString);
        }
        catch (ArgumentException)
        {
            // WHY: The parser's message may repeat a part of the value, which can carry a password, so it is dropped rather than wrapped.
            throw new ArgumentException("The value is not a PostgreSQL connection string.", nameof(connectionString));
        }
    }

    private static TimeSpan? WholeSeconds(TimeSpan? value) =>
        value is not { } duration || (duration > TimeSpan.Zero && duration.Ticks % TimeSpan.TicksPerSecond == 0 && duration.TotalSeconds <= int.MaxValue)
            ? value
            : throw new ArgumentOutOfRangeException(nameof(value), value, "The duration must be a positive whole number of seconds.");
}
