using Aspire.Hosting;

namespace SharedKernel.Aspire.Hosting.Tests.Component;

/// <summary>The options of the PostgreSQL server metrics that the tests share.</summary>
internal static class MetricsOptions
{
    /// <summary>Gets the Collector configuration file of the tests, which is never read.</summary>
    public static string ConfigurationFile { get; } = Path.Combine(Path.GetTempPath(), "postgresql-server.yaml");

    /// <summary>Names the file, the server and the two secret parameters.</summary>
    /// <param name="options">The options to fill.</param>
    public static void Configure(PostgreSqlServerMetricsOptions options)
    {
        options.ConfigurationFile = ConfigurationFile;
        options.ServerResourceName = "server";
        options.UsernameParameterName = "metrics-user";
        options.PasswordParameterName = "metrics-password";
    }
}
