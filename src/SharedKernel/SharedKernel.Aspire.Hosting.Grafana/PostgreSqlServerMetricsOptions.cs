namespace Aspire.Hosting;

/// <summary>Describes the PostgreSQL server metrics that a local OpenTelemetry Collector scrapes.</summary>
public sealed class PostgreSqlServerMetricsOptions
{
    /// <summary>Gets or sets the Collector configuration file that defines the receiver and its metrics pipeline. Required.</summary>
    public string ConfigurationFile { get; set; } = string.Empty;

    /// <summary>Gets or sets the resource name of the PostgreSQL server, which the Collector reaches by this host name. Required.</summary>
    public string ServerResourceName { get; set; } = string.Empty;

    /// <summary>Gets or sets the secret parameter name of the monitoring user. Required.</summary>
    public string UsernameParameterName { get; set; } = string.Empty;

    /// <summary>Gets or sets the secret parameter name of the monitoring user's password. Required.</summary>
    public string PasswordParameterName { get; set; } = string.Empty;

    /// <summary>Gets or sets the Collector variable that receives the server host name.</summary>
    public string HostVariable { get; set; } = "POSTGRES_SERVER_METRICS_HOST";

    /// <summary>Gets or sets the Collector variable that receives the monitoring user.</summary>
    public string UsernameVariable { get; set; } = "POSTGRES_SERVER_METRICS_USER";

    /// <summary>Gets or sets the Collector variable that receives the monitoring user's password.</summary>
    public string PasswordVariable { get; set; } = "POSTGRES_SERVER_METRICS_PASSWORD";

    /// <summary>Gets or sets the resource name of the Collector. The default is the one of the local LGTM stack.</summary>
    public string CollectorResourceName { get; set; } = GrafanaLgtmStackDefaults.ResourceNames.OpenTelemetryCollector;

    /// <summary>Gets or sets the AppHost configuration key whose value <c>true</c> turns the metrics on.</summary>
    public string EnabledKey { get; set; } = "Aspire:Features:PostgreSqlServerMetrics";

    /// <summary>Throws when a required option is blank.</summary>
    /// <exception cref="ArgumentException">A required option is blank.</exception>
    internal void Validate()
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(ConfigurationFile);
        ArgumentException.ThrowIfNullOrWhiteSpace(ServerResourceName);
        ArgumentException.ThrowIfNullOrWhiteSpace(UsernameParameterName);
        ArgumentException.ThrowIfNullOrWhiteSpace(PasswordParameterName);
        ArgumentException.ThrowIfNullOrWhiteSpace(HostVariable);
        ArgumentException.ThrowIfNullOrWhiteSpace(UsernameVariable);
        ArgumentException.ThrowIfNullOrWhiteSpace(PasswordVariable);
        ArgumentException.ThrowIfNullOrWhiteSpace(CollectorResourceName);
        ArgumentException.ThrowIfNullOrWhiteSpace(EnabledKey);
    }
}
