using Microsoft.Extensions.DependencyInjection;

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
}
