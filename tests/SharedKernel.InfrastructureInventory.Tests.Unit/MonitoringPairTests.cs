namespace SharedKernel.InfrastructureInventory.Tests.Unit;

/// <summary>Checks the origins and error-header constraints of the monitoring applications before any request.</summary>
public sealed class MonitoringPairTests
{
    [Theory]
    [InlineData("valid", true)]
    [InlineData("tls-direct", true)]
    [InlineData("relative", false)]
    [InlineData("http", false)]
    [InlineData("scheme", false)]
    [InlineData("userinfo", false)]
    [InlineData("query", false)]
    [InlineData("fragment", false)]
    [InlineData("path", false)]
    [InlineData("missing-auth-path", false)]
    [InlineData("shared-status", false)]
    [InlineData("shared-notifications", false)]
    [InlineData("empty-topic", false)]
    [InlineData("topic-path", false)]
    [InlineData("long-topic", false)]
    [InlineData("empty-required", false)]
    [InlineData("invalid-name", false)]
    [InlineData("duplicate", false)]
    [InlineData("conflict", false)]
    [InlineData("duplicate-pair", false)]
    public void Validates_monitoring_pair_declarations(string scenario, bool valid)
    {
        // Arrange
        var status = scenario switch
        {
            "relative" => new Uri("/status", UriKind.Relative),
            "http" => new Uri("http://status.example"),
            "userinfo" => new Uri("https://operator@status.example"),
            "query" => new Uri("https://status.example/?q=a"),
            "fragment" => new Uri("https://status.example/#x"),
            "path" => new Uri("https://status.example/dashboard"),
            _ => new Uri("https://status.example")
        };
        var pair = new MonitoringPair
        {
            Id = "trial",
            StatusIngress = status,
            AuthorizationEndpoint = new Uri(scenario == "missing-auth-path" ? "https://id.example" : "https://id.example/authorize/"),
            DirectStatus = new Uri(scenario switch { "scheme" => "ftp://direct.example", "tls-direct" => "https://direct.example", _ => "http://direct.example:8500" }),
            Notifications = new Uri("https://notifications.example"),
            StandbyStatus = new Uri(scenario == "shared-status" ? "https://status.example" : "https://standby.example"),
            StandbyNotifications = new Uri(scenario == "shared-notifications" ? "https://notifications.example" : "https://other.example"),
            Topic = scenario switch { "empty-topic" => "", "topic-path" => "a/b", "long-topic" => new string('a', 65), _ => "trial_8-alerts" },
            RequiredErrorHeaders = scenario switch { "duplicate" => ["X-Test", "x-test"], "invalid-name" => ["bad name"], "empty-required" => [], _ => ["X-Test"] },
            ForbiddenErrorHeaders = scenario == "conflict" ? ["x-test"] : ["Server"]
        };
        var inventory = new Inventory([], [], []) { MonitoringPairs = scenario == "duplicate-pair" ? [pair, pair] : [pair] };

        // Act, Assert
        InventoryValidator.Validate(inventory).ShouldBeAcceptedWhen(valid);
    }
}
