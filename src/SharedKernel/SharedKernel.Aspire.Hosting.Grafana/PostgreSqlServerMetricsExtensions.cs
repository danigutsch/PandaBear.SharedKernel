namespace Aspire.Hosting;

/// <summary>Adds PostgreSQL server metrics to the local OpenTelemetry Collector.</summary>
public static class PostgreSqlServerMetricsExtensions
{
    /// <summary>
    /// Adds the Collector configuration file and the connection variables of a PostgreSQL server when the AppHost configuration turns the
    /// metrics on, and does nothing otherwise.
    /// </summary>
    /// <param name="builder">The distributed application builder.</param>
    /// <param name="configure">Names the configuration file, the server and the monitoring user parameters.</param>
    /// <returns><see langword="true"/> when the Collector was configured.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="builder"/> or <paramref name="configure"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">A required option is blank.</exception>
    /// <exception cref="InvalidOperationException">The AppHost has no Collector resource of the configured name.</exception>
    /// <remarks>
    /// The monitoring user and its password are secret parameters, so the configuration file never holds them. A host that uses a database
    /// server that it does not own, or that has no monitoring user on the server, does not call this method.
    /// </remarks>
    public static bool AddPostgreSqlServerMetrics(this IDistributedApplicationBuilder builder, Action<PostgreSqlServerMetricsOptions> configure)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentNullException.ThrowIfNull(configure);

        var options = new PostgreSqlServerMetricsOptions();
        configure(options);
        options.Validate();

        if (!string.Equals(builder.Configuration[options.EnabledKey], "true", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var collector = builder.Resources.OfType<OpenTelemetryCollectorResource>()
            .SingleOrDefault(resource => resource.Name == options.CollectorResourceName)
            ?? throw new InvalidOperationException($"The AppHost has no OpenTelemetry Collector resource named '{options.CollectorResourceName}'.");
        var username = builder.AddParameter(options.UsernameParameterName, secret: true);
        var password = builder.AddParameter(options.PasswordParameterName, secret: true);
        builder.CreateResourceBuilder(collector)
            .WithConfig(Path.GetFullPath(options.ConfigurationFile))
            .WithEnvironment(options.HostVariable, options.ServerResourceName)
            .WithEnvironment(options.UsernameVariable, username)
            .WithEnvironment(options.PasswordVariable, password);
        return true;
    }
}
