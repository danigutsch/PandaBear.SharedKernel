using SharedKernel.InfrastructureInventory;

namespace SharedKernel.ServiceRecovery.Tool.Tests.Component;

/// <summary>Checks that a different project, service or native mount cannot be mistaken for the selected site.</summary>
public sealed class NativeSelectionTests
{
    [Theory]
    [InlineData("", "site-a", "forge", "[]")]
    [InlineData("not-a-container", "site-a", "forge", "[]")]
    [InlineData("abcdefabcdef", "other", "forge", "[]")]
    [InlineData("abcdefabcdef", "site-a", "other", "[]")]
    [InlineData("abcdefabcdef", "site-a", "forge", "[null]")]
    [InlineData("abcdefabcdef", "site-a", "forge", """[{"Type":"volume","Destination":"/target","Source":"/approved"}]""")]
    [InlineData("abcdefabcdef", "site-a", "forge", """[{"Type":"bind","Destination":"/target","Source":"/other"}]""")]
    public async Task Refuses_an_unrelated_native_identity_or_mount(string id, string project, string service, string mounts)
    {
        // Arrange
        using var root = new TemporaryDirectory();
        var scenario = new ScriptedDocker(root.Path, id, project, service, mounts);
        var instance = scenario.Instance();
        var required = new Dictionary<string, string>(StringComparer.Ordinal) { ["/target"] = "/approved" };

        // Act
        Func<Task> open = async () => await instance.Docker.Container("forge", required, TestContext.Current.CancellationToken);

        // Assert
        await open.ShouldThrow<RecoveryException>();
        scenario.Requests.Any(request => request.Arguments.Contains("stop")).ShouldBeFalse();
    }

    [Theory]
    [InlineData("", "trusted", true)]
    [InlineData("-other", "trusted", true)]
    [InlineData("site-a", "bad/project", true)]
    [InlineData("site-a", "trusted", false)]
    [InlineData("UPPER", "trusted", true)]
    public void Refuses_an_invalid_native_selector_or_unavailable_compose_artifact(string project, string context, bool exists)
    {
        // Arrange
        using var root = new TemporaryDirectory();
        var artifact = Path.Join(root.Path, "compose.yaml");
        if (exists)
        {
            File.WriteAllText(artifact, "services: {}");
        }

        var inventory = new Inventory([], [], []);
        Action select = () => RecoveryDeployment.Select(inventory, "host", "forge", project, artifact, context);

        // Act
        var refusal = select.ShouldThrow<ArgumentException>();

        // Assert
        refusal.Message.ShouldContain("stable project", StringComparison.Ordinal);
    }
}
