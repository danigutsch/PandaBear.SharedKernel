namespace SharedKernel.Repositories.Tests.Unit;

/// <summary>Guards the labels of work items and their synchronization without a checkout.</summary>
public sealed class WorkItemLabelsTests
{
    [Fact]
    public void Every_label_is_accepted_by_the_forges()
    {
        // Act
        LockAndLabelValidation.Validate(WorkItemLabels.All);

        // Assert
        WorkItemLabels.All.Select(static label => label.Name).ShouldBe(
            [WorkItemLabels.Ready, WorkItemLabels.NeedsInformation, WorkItemLabels.Working, WorkItemLabels.Blocked, WorkItemLabels.InReview]);
    }

    [Fact]
    public async Task Given_labels_are_previewed_and_then_written_and_others_are_kept()
    {
        // Arrange
        var other = new RepositoryLabel("bug", "ff0000", "A bug");
        var store = new InMemoryLabelStore(other, WorkItemLabels.All[0] with { Color = "000000" });
        await using var output = new InvariantStringWriter();

        // Act
        await RepositoryLabelSync.Run(WorkItemLabels.All, store, force: false, output, TestContext.Current.CancellationToken);
        var afterPreview = store.Labels.Count;
        await RepositoryLabelSync.Run(WorkItemLabels.All, store, force: true, output, TestContext.Current.CancellationToken);

        // Assert
        afterPreview.ShouldBe(2);
        store.Labels.ShouldBe([other, .. WorkItemLabels.All]);
        output.ToString().ShouldContain("owner/name: 4 created, 1 updated, and 0 unchanged labels.", StringComparison.Ordinal);
    }
}
