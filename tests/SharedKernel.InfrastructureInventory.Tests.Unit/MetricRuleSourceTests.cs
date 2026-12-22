namespace SharedKernel.InfrastructureInventory.Tests.Unit;

/// <summary>Exercises site-owned rule mounts and evaluator selection on a VictoriaMetrics service.</summary>
public sealed class MetricRuleSourceTests
{
    [Theory]
    [InlineData("native/rules", "up{job=\"warehouse\"}", true)]
    [InlineData("../rules", "up", false)]
    [InlineData("/outside", "up", false)]
    [InlineData("native/ru\nles", "up", false)]
    [InlineData("native/rules", " ", false)]
    public void The_rule_source_must_stay_inside_the_site_and_select_a_real_evaluator(string directory, string query, bool expected)
    {
        // Arrange
        var store = new VictoriaMetricsService("store", "example-1", "/srv/store", 30) { Rules = new MetricRuleSource(directory, query) };

        // Act
        var site = InventoryFixture.WithServices(store);

        // Assert
        InventoryValidator.Validate(site).ShouldBeAcceptedWhen(expected);
    }
}
