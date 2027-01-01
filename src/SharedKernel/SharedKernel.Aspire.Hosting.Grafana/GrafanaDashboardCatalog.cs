using System.Text.Json;

namespace Aspire.Hosting;

/// <summary>
/// Lists the Grafana dashboards that ship with the package and gives access to their JSON.
/// </summary>
/// <remarks>
/// Each dashboard reads the telemetry of one SharedKernel package and carries no application names. The
/// dashboards are provisioned by <see cref="GrafanaLgtmStackResourceExtensions.AddGrafana"/> next to the dashboards
/// of the consuming application; an application dashboard with the same UID replaces the shipped one.
/// </remarks>
public static class GrafanaDashboardCatalog
{
    private const string ResourcePrefix = "Dashboards/";

    private static readonly (string Uid, string OwnerPackage)[] Owners =
    [
        ("collector-gateway", "PandaBear.SharedKernel.Aspire.Hosting.Grafana"),
        ("event-store", "PandaBear.SharedKernel.EventSourcing.Npgsql"),
        ("http-platform", "PandaBear.SharedKernel.AspNetCore"),
        ("logs", "PandaBear.SharedKernel.Observability"),
        ("mediator", "PandaBear.SharedKernel.Mediator"),
        ("npgsql-client-pools", "PandaBear.SharedKernel.Observability.Npgsql"),
        ("polling-liveness", "PandaBear.SharedKernel.Scheduling"),
        ("postgresql-observability", "PandaBear.SharedKernel.Observability.Npgsql"),
        ("runtime", "PandaBear.SharedKernel.Observability"),
        ("traces", "PandaBear.SharedKernel.Observability"),
    ];

    /// <summary>Gets the shipped dashboards ordered by UID.</summary>
    public static IReadOnlyList<GrafanaDashboardDescriptor> Dashboards { get; } =
        [.. Owners.Select(owner => new GrafanaDashboardDescriptor(owner.Uid, owner.OwnerPackage))];

    /// <summary>Reads the JSON of a shipped dashboard.</summary>
    /// <param name="uid">The UID of the dashboard.</param>
    /// <returns>The dashboard JSON.</returns>
    /// <exception cref="ArgumentException"><paramref name="uid"/> is empty, white-space, or names no shipped dashboard.</exception>
    /// <exception cref="InvalidOperationException">The dashboard is missing from the package.</exception>
    public static string ReadJson(string uid)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(uid);
        if (!Dashboards.Any(dashboard => string.Equals(dashboard.Uid, uid, StringComparison.Ordinal)))
        {
            throw new ArgumentException($"No shipped Grafana dashboard has the UID '{uid}'.", nameof(uid));
        }

        var name = $"{ResourcePrefix}{uid}.json";
        using var stream = typeof(GrafanaDashboardCatalog).Assembly.GetManifestResourceStream(name) ?? throw MissingResource(name);
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    /// <summary>Opens an embedded resource of the package.</summary>
    /// <exception cref="InvalidOperationException">The resource is missing from the package.</exception>
    internal static Stream OpenResource(string name) =>
        typeof(GrafanaDashboardCatalog).Assembly.GetManifestResourceStream(name)
        ?? throw MissingResource(name);

    /// <summary>Lists the embedded resource names that start with a prefix.</summary>
    internal static IEnumerable<string> ResourceNames(string prefix) =>
        typeof(GrafanaDashboardCatalog).Assembly.GetManifestResourceNames()
            .Where(name => name.StartsWith(prefix, StringComparison.Ordinal))
            .Order(StringComparer.Ordinal);

    /// <summary>Reads the UID of a dashboard JSON document.</summary>
    /// <exception cref="InvalidOperationException">The dashboard has no UID.</exception>
    internal static string ReadUid(string dashboardJson)
    {
        using var document = JsonDocument.Parse(dashboardJson);
        return document.RootElement.TryGetProperty("uid", out var uid) && uid.GetString() is { Length: > 0 } value
            ? value
            : throw new InvalidOperationException("A Grafana dashboard has no uid.");
    }

    private static InvalidOperationException MissingResource(string name) =>
        new($"The embedded resource '{name}' is missing from the package.");
}
