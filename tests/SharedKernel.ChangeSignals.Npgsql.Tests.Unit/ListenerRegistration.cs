using System.Diagnostics.Metrics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace SharedKernel.ChangeSignals.Npgsql.Tests.Unit;

/// <summary>Registers the listener with valid options that a test changes in one place.</summary>
internal static class ListenerRegistration
{
    /// <summary>A well-formed connection string of a host that does not exist.</summary>
    public const string ConnectionString = "Host=db.invalid;Username=app;Password=not-a-secret";

    /// <summary>Sets the connection string and the channel <c>runs</c>.</summary>
    /// <param name="options">The options to fill.</param>
    public static void Valid(PostgreSqlChangeSignalOptions options)
    {
        options.ConnectionString = ConnectionString;
        options.Channels.Add("runs");
    }

    /// <summary>Registers the listener in a new service collection with valid options after <paramref name="change"/> changed them.</summary>
    /// <param name="change">Changes the valid options.</param>
    /// <returns>The service collection.</returns>
    public static ServiceCollection With(Action<PostgreSqlChangeSignalOptions> change)
    {
        var services = new ServiceCollection();
        _ = services.AddPostgreSqlChangeSignals(options =>
        {
            Valid(options);
            change(options);
        });
        return services;
    }

    /// <summary>Creates a hub with the channel <c>runs</c>.</summary>
    /// <returns>The hub.</returns>
    public static ChangeSignalHub Hub() => new(["runs"], NullLogger<ChangeSignalHub>.Instance);

    /// <summary>Creates a listener with valid options that is never started, so it never connects.</summary>
    /// <param name="hub">The hub of the listener.</param>
    /// <param name="meterFactory">The meter factory of the host, or null for a meter of the listener's own.</param>
    /// <returns>The listener.</returns>
    public static PostgreSqlChangeListener Listener(ChangeSignalHub hub, IMeterFactory? meterFactory)
    {
        var options = new PostgreSqlChangeSignalOptions();
        Valid(options);
        return new PostgreSqlChangeListener(options, hub, TimeProvider.System, NullLogger<PostgreSqlChangeListener>.Instance, meterFactory);
    }
}
