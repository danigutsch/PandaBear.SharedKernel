namespace SharedKernel.InfrastructureInventory.Yaml.Tests.Unit;

/// <summary>Verifies strict versioned YAML input for the native monitoring checks.</summary>
public sealed class MonitoringSiteTests
{
    private const string Document = """
        schemaVersion: 1
        networks: []
        roles: []
        hosts: []
        monitoringPairs:
          - id: studio
            statusIngress: https://status.example
            authorizationEndpoint: https://auth.example/authorize/
            directStatus: http://192.0.2.7:8900
            notifications: https://post.example
            standbyStatus: https://standby.example
            standbyNotifications: https://alternate.example
            topic: studio_team
            requiredErrorHeaders: [X-Gateway]
            forbiddenErrorHeaders: [Server]
        """;

    [Fact]
    public void Retains_the_native_endpoints_topic_and_header_policy()
    {
        // Act
        var pair = InventoryYamlReader.Read(Document).ShouldBeSuccess().MonitoringPairs.ShouldHaveSingleItem();

        // Assert
        pair.Id.ShouldBe("studio");
        pair.StatusIngress.Host.ShouldBe("status.example");
        pair.AuthorizationEndpoint.AbsolutePath.ShouldBe("/authorize/");
        pair.DirectStatus.Port.ShouldBe(8900);
        pair.Notifications.Host.ShouldBe("post.example");
        pair.StandbyStatus.Host.ShouldBe("standby.example");
        pair.StandbyNotifications.Host.ShouldBe("alternate.example");
        pair.Topic.ShouldBe("studio_team");
        pair.RequiredErrorHeaders.ShouldBe(["X-Gateway"]);
        pair.ForbiddenErrorHeaders.ShouldBe(["Server"]);
    }

    [Theory]
    [InlineData("https://post.example", "relative/path")]
    [InlineData("notifications:", "renamedField:")]
    [InlineData("topic: studio_team", "unknownField: studio_team")]
    [InlineData("requiredErrorHeaders: [X-Gateway]", "requiredErrorHeaders: x")]
    [InlineData("forbiddenErrorHeaders: [Server]", "forbiddenErrorHeaders: [{name: Server}]")]
    public void Refuses_invalid_or_unrecognized_monitoring_fields(string original, string replacement)
    {
        // Act, Assert
        InventoryYamlReader.Read(Document.Replace(original, replacement, StringComparison.Ordinal)).IsFailure.ShouldBeTrue();
    }
}
