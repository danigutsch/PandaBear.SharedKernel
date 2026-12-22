namespace SharedKernel.InfrastructureInventory.Tests.Unit;

/// <summary>Checks that each dashboard exception is uniquely tied to a real native source and a reason.</summary>
public sealed class MetricDashboardSourceTests
{
    [Theory]
    [InlineData("boards", "24h", "sample.json", "title", "depth", "first deployment", true, false, true)]
    [InlineData("../boards", "24h", "sample.json", "title", "depth", "why", true, false, false)]
    [InlineData("boards\n", "24h", "sample.json", "title", "depth", "why", true, false, false)]
    [InlineData("boards", "days", "sample.json", "title", "depth", "why", true, false, false)]
    [InlineData("boards", "24h", "../sample.json", "title", "depth", "why", true, false, false)]
    [InlineData("boards", "24h", "sub/sample.json", "title", "depth", "why", true, false, false)]
    [InlineData("boards", "24h", "sample.txt", "title", "depth", "why", true, false, false)]
    [InlineData("boards", "24h", "sample.json", " ", "depth", "why", true, false, false)]
    [InlineData("boards", "24h", "sample.json", "title", " ", "why", true, false, false)]
    [InlineData("boards", "24h", "sample.json", "title", "depth", " ", true, false, false)]
    [InlineData("boards", "24h", "sample.json", "title", "depth", "why", true, true, false)]
    [InlineData("boards", "24h", "sample.json", "title", "depth", "why", false, false, false)]
    public void Rejects_ambiguous_misplaced_or_incomplete_declarations(string dir, string window, string board, string title,
        string expression, string reason, bool reviewed, bool repeated, bool valid)
    {
        // Arrange
        var panel = new MetricPanelExpectation(board, title, expression, reason);
        var store = new VictoriaMetricsService("store", "example-1", "/srv/store", 30)
        {
            Scrape = reviewed ? new MetricsScrapeConfiguration(new MetricsScrapeFile("scrape.yml", new string('a', 64)), [], []) : null,
            Dashboards = new MetricDashboardSource(dir, window, [panel], repeated ? [panel] : [])
        };

        // Act, Assert
        InventoryValidator.Validate(InventoryFixture.WithServices(store)).ShouldBeAcceptedWhen(valid);
    }
}
