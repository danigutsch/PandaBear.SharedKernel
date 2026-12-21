using SharedKernel.InfrastructureInventory;
using SharedKernel.InfrastructureInventory.Yaml;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Exercises the normal service planner's three native archive processes and two distinct storage classes.</summary>
public sealed class PaperlessGuestTests
{
    [Fact]
    public async Task Normal_plan_requires_the_web_private_postgres_and_queue_and_observes_the_external_library()
    {
        // Act
        var loaded = await InventoryYamlReader.ReadFile(Path.Join(AppContext.BaseDirectory, "Sites", "paperless.yaml"), TestContext.Current.CancellationToken);

        // Assert
        var site = loaded.ShouldBeSuccess();
        var archive = site.Services.OfType<PaperlessService>().ShouldHaveSingleItem();
        var members = DeployedService.From(archive).Processes.Order(StringComparer.Ordinal).ToArray();

        members.ShouldBe([archive.Id, archive.Id + "-broker", archive.Id + "-db"]);
        var layout = ServiceGuest.Layout([archive]);
        layout.ShouldContain(archive.StorageRoot);
        layout.ShouldContain(archive.Library.Root);
        layout.ShouldContain("paperless-library:" + archive.Library.MarkerSha256);
    }
}
