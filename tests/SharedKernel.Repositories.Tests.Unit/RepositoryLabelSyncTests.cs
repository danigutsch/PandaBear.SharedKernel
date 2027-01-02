using SharedKernel.Forge;

namespace SharedKernel.Repositories.Tests.Unit;

/// <summary>Guards the synchronization of labels without a checkout.</summary>
public sealed class RepositoryLabelSyncTests
{
    private static readonly RepositoryLabel[] Given = [new("ready", "0e8a16", "Ready"), new("working", "1d76db", "In work"), new("blocked", "b60205", "Blocked")];

    [Fact]
    public async Task Given_labels_are_previewed_and_then_written_and_others_are_kept()
    {
        // Arrange
        var other = new RepositoryLabel("bug", "ff0000", "A bug");
        var store = new InMemoryLabelStore(other, Given[0] with { Color = "000000" });
        await using var output = new InvariantStringWriter();

        // Act
        await RepositoryLabelSync.Run(Given, store, force: false, output, TestContext.Current.CancellationToken);
        var afterPreview = store.Labels.Count;
        await RepositoryLabelSync.Run(Given, store, force: true, output, TestContext.Current.CancellationToken);

        // Assert
        afterPreview.ShouldBe(2);
        store.Labels.ShouldBe([other, .. Given]);
        output.ToString().ShouldContain("owner/name: 2 created, 1 updated, and 0 unchanged labels.", StringComparison.Ordinal);
    }
}
