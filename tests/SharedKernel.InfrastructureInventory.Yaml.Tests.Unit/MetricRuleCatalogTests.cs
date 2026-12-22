using SharedKernel.Testing;

namespace SharedKernel.InfrastructureInventory.Yaml.Tests.Unit;

/// <summary>Reads native vmalert rule files from the declared mount and rejects unverifiable inputs.</summary>
public sealed class MetricRuleCatalogTests
{
    [Fact]
    public async Task Reads_both_rule_kinds_in_native_filename_order_with_their_full_fields()
    {
        // Arrange
        using var root = new TemporaryDirectory();
        var rules = Directory.CreateDirectory(Path.Join(root.Path, "source"));
        await File.WriteAllTextAsync(Path.Join(rules.FullName, "two.yml"), "groups: [{name: blue, rules: [{alert: QueueHigh, expr: depth, annotations: {summary: backlog}}]}]", TestContext.Current.CancellationToken);
        await File.WriteAllTextAsync(Path.Join(rules.FullName, "one.yml"), "groups: [{rules: [{record: queue_sum, expr: sum(depth)}]}]", TestContext.Current.CancellationToken);

        // Act
        var result = await MetricRuleCatalog.Read(root.Path, "source", TestContext.Current.CancellationToken);

        // Assert
        var rows = result.ShouldBeSuccess();
        rows.Count.ShouldBe(2);
        rows[0]!["file"]!.GetValue<string>().ShouldBe("one.yml");
        rows[0]!["group"]!.GetValue<string>().ShouldBe("?");
        rows[1]!["annotations"]!["summary"]!.GetValue<string>().ShouldBe("backlog");
    }

    [Theory]
    [InlineData("groups: []", true)]
    [InlineData("groups: [{name: blue}]", false)]
    [InlineData("{}", false)]
    [InlineData("groups: [{rules: [arbitrary]}]", false)]
    [InlineData("groups: [{rules: [{expr: depth}]}]", false)]
    [InlineData("groups: [", false)]
    [InlineData("large", false)]
    public async Task A_local_rule_catalog_reports_its_actual_readability(string text, bool ok)
    {
        // Arrange
        using var root = new TemporaryDirectory();
        var directory = Directory.CreateDirectory(Path.Join(root.Path, "rules"));
        var contents = text == "large" ? new string('x', 1024 * 1024 + 1) : text;
        await File.WriteAllTextAsync(Path.Join(directory.FullName, "rules.yml"), contents, TestContext.Current.CancellationToken);

        // Act
        var result = await MetricRuleCatalog.Read(root.Path, "rules", TestContext.Current.CancellationToken);

        // Assert
        result.IsSuccess.ShouldBe(ok);
        var missingCatalog = await MetricRuleCatalog.Read(root.Path, "missing", TestContext.Current.CancellationToken);
        missingCatalog.IsFailure.ShouldBeTrue();
        var escapingCatalog = await MetricRuleCatalog.Read(root.Path, "../rules", TestContext.Current.CancellationToken);
        escapingCatalog.IsFailure.ShouldBeTrue();
    }

    [Theory]
    [InlineData("rules", "up", true)]
    [InlineData("../rules", "up", false)]
    [InlineData("rules", "", false)]
    public void The_public_site_reader_validates_native_rule_declarations(string directory, string expression, bool valid)
    {
        // Arrange
        var yaml = $$$"""
            schemaVersion: 1
            networks: [{id: transport}]
            roles: []
            hosts: [{id: station, roles: [], addresses: [{network: transport, value: 192.0.2.3}], hardwareFacts: {}}]
            services:
              - id: store
                host: station
                type: victoriametrics
                storageRoot: /srv/test
                retentionDays: 5
                rules: {directory: '{{{directory}}}', evaluatorQuery: '{{{expression}}}'}
            """;

        // Act
        var result = InventoryYamlReader.Read(yaml);

        // Assert
        result.IsSuccess.ShouldBe(valid);
        if (valid)
        {
            var store = result.Value.Services.OfType<VictoriaMetricsService>().ShouldHaveSingleItem();
            store.Rules!.EvaluatorQuery.ShouldBe(expression);
            store.Rules.Directory.ShouldBe(directory);
        }
    }
}
