using System.Net.Http.Headers;

namespace SharedKernel.Forge.Forgejo.Tests.Unit;

/// <summary>Guards that a destination sends its token to its repository and shows it in no text.</summary>
[Trait(TestTraitNames.CapabilityName, "Forge")]
public sealed class ForgejoDestinationTests
{
    [Fact]
    public async Task The_forge_of_a_destination_reads_its_repository_with_its_token()
    {
        // Arrange
        using var scenario = new ForgejoScenario();
        scenario.EnqueuePage("[]", total: 0);
        var destination = new ForgejoDestination(new Uri("https://forge.example/"), "team/project", "token-value", "token from a test");

        // Act
        using var forge = destination.CreateForge(scenario.Handler, new ProductInfoHeaderValue("test", "1"));
        await forge.ListOpen(TestContext.Current.CancellationToken);

        // Assert
        destination.Summary.ShouldBe("team/project at https://forge.example/: token from a test");
        var request = scenario.Handler.Requests[0];
        request.PathAndQuery.ShouldStartWith("/api/v1/repos/team/project/", StringComparison.Ordinal);
        request.Message.Headers.Authorization.ShouldNotBeNull().Parameter.ShouldBe("token-value");
    }
}
