using Aspire.Hosting;

namespace SharedKernel.Aspire.Hosting.Tests.Component;

/// <summary>Tests how the shipped Grafana configuration is merged with the configuration of an application.</summary>
public sealed class GrafanaConfigurationStagingTests
{
    [Fact]
    public void Without_an_application_folder_the_shipped_dashboards_and_provisioning_are_staged()
    {
        // Arrange
        using var application = new TemporaryGrafanaApplication();

        // Act
        var staged = GrafanaConfigurationStaging.Stage("grafana", application.Absent("grafana"), includeDashboards: true);

        // Assert
        Directory.EnumerateFiles(Path.Combine(staged, "dashboards"), "*.json").Select(Path.GetFileNameWithoutExtension).Order(StringComparer.Ordinal)
            .ShouldBe(GrafanaDashboardCatalog.Dashboards.Select(dashboard => dashboard.Uid).Order(StringComparer.Ordinal));
        File.ReadAllText(Path.Combine(staged, "provisioning", "datasources", "datasources.yaml")).ShouldContain("uid: Prometheus", StringComparison.Ordinal);
        File.ReadAllText(Path.Combine(staged, "provisioning", "dashboards", "dashboards.yaml")).ShouldContain("/var/lib/grafana/dashboards", StringComparison.Ordinal);
    }

    [Fact]
    public void An_application_dashboard_with_a_new_uid_is_added_next_to_the_shipped_ones()
    {
        // Arrange
        using var application = new TemporaryGrafanaApplication();
        var root = application.Write("dashboards/document-operations.json", TemporaryGrafanaApplication.Dashboard("document-operations", "Document operations"));

        // Act
        var staged = GrafanaConfigurationStaging.Stage("grafana", root, includeDashboards: true);

        // Assert
        File.Exists(Path.Combine(staged, "dashboards", "document-operations.json")).ShouldBeTrue();
        File.Exists(Path.Combine(staged, "dashboards", "event-store.json")).ShouldBeTrue();
        Directory.EnumerateFiles(Path.Combine(staged, "dashboards")).Count().ShouldBe(GrafanaDashboardCatalog.Dashboards.Count + 1);
    }

    [Fact]
    public void An_application_dashboard_with_a_shipped_uid_replaces_the_shipped_dashboard()
    {
        // Arrange
        using var application = new TemporaryGrafanaApplication();
        var root = application.Write("dashboards/event-store.json", TemporaryGrafanaApplication.Dashboard("event-store", "Custom event store"));

        // Act
        var staged = GrafanaConfigurationStaging.Stage("grafana", root, includeDashboards: true);

        // Assert
        var uids = Directory.EnumerateFiles(Path.Combine(staged, "dashboards"), "*.json")
            .Select(file => GrafanaDashboardCatalog.ReadUid(File.ReadAllText(file)))
            .ToArray();
        uids.Count(uid => uid == "event-store").ShouldBe(1);
        File.ReadAllText(Path.Combine(staged, "dashboards", "event-store.json")).ShouldContain("Custom event store", StringComparison.Ordinal);
    }

    [Fact]
    public void An_application_dashboard_with_a_shipped_uid_in_another_file_still_replaces_the_shipped_dashboard()
    {
        // Arrange
        using var application = new TemporaryGrafanaApplication();
        var root = application.Write("dashboards/team/events.json", TemporaryGrafanaApplication.Dashboard("event-store", "Custom event store"));

        // Act
        var staged = GrafanaConfigurationStaging.Stage("grafana", root, includeDashboards: true);

        // Assert
        File.Exists(Path.Combine(staged, "dashboards", "event-store.json")).ShouldBeFalse();
        File.ReadAllText(Path.Combine(staged, "dashboards", "team", "events.json")).ShouldContain("Custom event store", StringComparison.Ordinal);
    }

    [Fact]
    public void An_application_file_named_like_a_shipped_dashboard_with_another_uid_is_rejected()
    {
        // Arrange
        using var application = new TemporaryGrafanaApplication();
        var root = application.Write("dashboards/logs.json", TemporaryGrafanaApplication.Dashboard("team-logs", "Team logs"));

        // Act
        var stage = () => GrafanaConfigurationStaging.Stage("grafana", root, includeDashboards: true);

        // Assert
        stage.ShouldThrow<InvalidOperationException>().Message.ShouldContain("name the file after its UID", StringComparison.Ordinal);
    }

    [Fact]
    public void An_application_provisioning_file_replaces_the_shipped_file_with_the_same_path()
    {
        // Arrange
        using var application = new TemporaryGrafanaApplication();
        application.Write("provisioning/alerting/rules.yaml", "apiVersion: 1\n");
        var root = application.Write("provisioning/datasources/datasources.yaml", "apiVersion: 1\n# replaced\n");

        // Act
        var staged = GrafanaConfigurationStaging.Stage("grafana", root, includeDashboards: true);

        // Assert
        File.ReadAllText(Path.Combine(staged, "provisioning", "datasources", "datasources.yaml")).ShouldContain("# replaced", StringComparison.Ordinal);
        File.Exists(Path.Combine(staged, "provisioning", "alerting", "rules.yaml")).ShouldBeTrue();
        File.Exists(Path.Combine(staged, "provisioning", "dashboards", "dashboards.yaml")).ShouldBeTrue();
    }

    [Fact]
    public void Restaging_after_the_application_removed_a_file_drops_the_stale_file_and_keeps_the_folder()
    {
        // Arrange
        using var application = new TemporaryGrafanaApplication();
        var root = application.Write("dashboards/document-operations.json", TemporaryGrafanaApplication.Dashboard("document-operations", "Document operations"));
        var first = GrafanaConfigurationStaging.Stage("grafana", root, includeDashboards: true);
        File.Delete(Path.Combine(root, "dashboards", "document-operations.json"));

        // Act
        var second = GrafanaConfigurationStaging.Stage("grafana", root, includeDashboards: true);

        // Assert
        second.ShouldBe(first);
        File.Exists(Path.Combine(second, "dashboards", "document-operations.json")).ShouldBeFalse();
        File.Exists(Path.Combine(second, "dashboards", "traces.json")).ShouldBeTrue();
    }

    [Theory]
    [InlineData("loki", "loki.yaml", "http_listen_port: 3100")]
    [InlineData("tempo", "tempo.yaml", "http_listen_port: 3200")]
    [InlineData("prometheus", "prometheus.yml", "opentelemetry-collector:8889")]
    public void Backend_defaults_are_staged_and_an_application_file_replaces_them(string folder, string file, string expected)
    {
        // Arrange
        using var application = new TemporaryGrafanaApplication();
        application.Write($"{folder}/{file}", "# replaced\n");

        // Act
        var defaults = GrafanaConfigurationStaging.Stage(folder, application.Absent(folder), includeDashboards: false);
        var replaced = GrafanaConfigurationStaging.Stage(folder, Path.Combine(application.Root, folder), includeDashboards: false);

        // Assert
        File.ReadAllText(Path.Combine(defaults, file)).ShouldContain(expected, StringComparison.Ordinal);
        File.ReadAllText(Path.Combine(replaced, file)).ShouldBe("# replaced\n");
    }

    [Fact]
    public void AddGrafana_mounts_the_staged_folders()
    {
        // Arrange
        using var application = new TemporaryGrafanaApplication();
        var root = application.Write("dashboards/document-operations.json", TemporaryGrafanaApplication.Dashboard("document-operations", "Document operations"));
        var builder = DistributedApplication.CreateBuilder([]);

        // Act
        var grafana = builder.AddGrafana("grafana", root);

        // Assert
        var dashboards = MountAnnotations.Mount(grafana.Resource, "/var/lib/grafana/dashboards");
        File.Exists(Path.Combine(dashboards.Source!, "document-operations.json")).ShouldBeTrue();
        File.Exists(Path.Combine(dashboards.Source!, "mediator.json")).ShouldBeTrue();
        File.Exists(Path.Combine(MountAnnotations.Mount(grafana.Resource, "/etc/grafana/provisioning").Source!, "datasources", "datasources.yaml")).ShouldBeTrue();
    }
}
