using Aspire.Hosting;
using SharedKernel.Documentation;

namespace SharedKernel.Aspire.Hosting.Tests.Component;

/// <summary>Tests that the Grafana dashboards shipped with the hosting package follow the dashboard contract and read only documented SharedKernel telemetry.</summary>
public sealed class GrafanaDashboardCatalogTests
{
    private static readonly string[] PlatformMetricPrefixes =
        ["otelcol_", "http_", "kestrel_", "dotnet_", "process_", "aspnetcore_", "db_client", "client_call"];

    [Fact]
    public void Every_shipped_dashboard_is_listed_with_an_owner_package()
    {
        // Arrange
        var resourceNames = typeof(GrafanaDashboardCatalog).Assembly.GetManifestResourceNames()
            .Where(name => name.StartsWith("Dashboards/", StringComparison.Ordinal))
            .Select(name => Path.GetFileNameWithoutExtension(name))
            .Order(StringComparer.Ordinal);

        // Act
        var listed = GrafanaDashboardCatalog.Dashboards;

        // Assert
        listed.Select(dashboard => dashboard.Uid).ShouldBe(resourceNames);
        listed.Where(dashboard => !dashboard.OwnerPackage.StartsWith("PandaBear.SharedKernel.", StringComparison.Ordinal)).ShouldBeEmpty();
        listed.Select(dashboard => dashboard.Uid).Distinct().Count().ShouldBe(listed.Count);
    }

    [Fact]
    public void Every_shipped_dashboard_follows_the_dashboard_contract()
    {
        // Arrange
        var dashboards = GrafanaDashboardCatalog.Dashboards;

        // Act
        var violations = dashboards.SelectMany(dashboard => GrafanaDashboardContract.Check(dashboard.Uid, GrafanaDashboardCatalog.ReadJson(dashboard.Uid)));

        // Assert
        string.Join('\n', violations).ShouldBe(string.Empty);
    }

    [Fact]
    public void Every_package_metric_a_shipped_dashboard_queries_is_in_the_telemetry_standard()
    {
        // Arrange
        var catalog = File.ReadAllText(Path.Combine(RepositoryRoot.Locate("SharedKernel.slnx"), "docs", "telemetry.md")).Replace('.', '_');
        var expressions = GrafanaDashboardCatalog.Dashboards
            .SelectMany(dashboard => GrafanaDashboardContract.Targets(GrafanaDashboardCatalog.ReadJson(dashboard.Uid))
                .Where(target => target.DatasourceType == "prometheus")
                .Select(target => (Owner: $"{dashboard.Uid}/{target.Panel}", target.Expression)));

        // Act
        var undocumented = expressions
            .SelectMany(entry => GrafanaDashboardContract.MetricNames(entry.Expression).Select(name => (entry.Owner, Name: name)))
            .Where(entry => !PlatformMetricPrefixes.Any(prefix => entry.Name.StartsWith(prefix, StringComparison.Ordinal))
                && !catalog.Contains(GrafanaDashboardContract.BaseMetricName(entry.Name), StringComparison.Ordinal))
            .Select(entry => $"{entry.Owner}: {entry.Name}")
            .Distinct(StringComparer.Ordinal);

        // Assert
        string.Join('\n', undocumented).ShouldBe(string.Empty);
    }

    [Fact]
    public void Shipped_dashboards_name_no_application_service_or_host()
    {
        // Arrange
        var applicationNames = new[] { "ViajantesTurismo", "viajantes", "catalog-", "admin-", "Management.Web" };

        // Act
        var offending = GrafanaDashboardCatalog.Dashboards
            .SelectMany(dashboard => applicationNames
                .Where(name => GrafanaDashboardCatalog.ReadJson(dashboard.Uid).Contains(name, StringComparison.OrdinalIgnoreCase))
                .Select(name => $"{dashboard.Uid}: {name}"));

        // Assert
        string.Join('\n', offending).ShouldBe(string.Empty);
    }

    [Fact]
    public void Reading_a_uid_that_names_no_shipped_dashboard_is_rejected()
    {
        // Arrange
        const string uid = "document-operations";

        // Act
        var read = () => GrafanaDashboardCatalog.ReadJson(uid);

        // Assert
        read.ShouldThrow<ArgumentException>().ParamName.ShouldBe("uid");
    }
}
