namespace Aspire.Hosting;

/// <summary>Describes a Grafana dashboard that ships with the package.</summary>
/// <param name="Uid">The dashboard UID, which is also its file name without the extension.</param>
/// <param name="OwnerPackage">The ID of the package whose telemetry the dashboard reads.</param>
public sealed record GrafanaDashboardDescriptor(string Uid, string OwnerPackage);
