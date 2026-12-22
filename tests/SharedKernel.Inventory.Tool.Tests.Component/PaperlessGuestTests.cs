
namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Exercises the normal service planner's three native archive processes and two distinct storage classes.</summary>
public sealed class PaperlessGuestTests
{
    [Fact]
    public async Task Normal_plan_requires_the_web_private_postgres_and_queue_and_observes_the_external_library()
    {
        // Arrange
        var (_, archive) = await PaperlessSample.Load();

        // Act
        var members = DeployedService.From(archive).Processes.Order(StringComparer.Ordinal).ToArray();

        // Assert
        members.ShouldBe([archive.Id, archive.Id + "-broker", archive.Id + "-db"]);
        var layout = ServiceGuest.Layout([archive]);
        layout.ShouldContain(archive.StorageRoot);
        layout.ShouldContain(archive.Library.Root);
        layout.ShouldContain("paperless-library:" + archive.Library.MarkerSha256);
    }
}
