using static SharedKernel.RepoConfig.Tool.Tests.Component.ResourceBudgetProcStatFixture;
using static SharedKernel.RepoConfig.Tool.ResourceBudgetProcess;

namespace SharedKernel.RepoConfig.Tool.Tests.Component;

/// <summary>Checks the post-stop tree observation while <c>Process.HasExited</c> still lags procfs.</summary>
[Trait(TestTraitNames.CategoryName, TestTraits.CommandLineCategory)]
public sealed class ResourceBudgetPostStopObservationTests
{
    private const int RootId = 4242;
    private const ulong RootStart = 5000;
    private static readonly ProcessIdentity Root = new(RootId, RootStart);
    private static readonly ProcessIdentity Descendant = new(4243, 5001);

    [Theory]
    [InlineData(null, 0UL)]
    [InlineData("Z", RootStart)]
    [InlineData("X", RootStart)]
    [InlineData("S", RootStart + 1)]
    public void Root_that_procfs_shows_as_exited_keeps_the_earlier_observation(string? state, ulong start)
    {
        // Arrange
        var contents = state is null ? null : Stat(RootId, state, start);
        Observation observed = new([Root, Descendant], true);

        // Act
        var result = ObserveAfterStop(observed, Root, Reader(RootId, contents, readable: true));

        // Assert
        result.Complete.ShouldBeTrue("Procfs established that the recorded root exited or its pid was reused.");
        result.Identities.ShouldBe([Root, Descendant]);
    }

    [Fact]
    public void Exited_root_keeps_an_earlier_incomplete_observation()
    {
        // Arrange
        Observation observed = new([Root], false);

        // Act
        var result = ObserveAfterStop(observed, Root, Reader(RootId, Stat(RootId, "Z", RootStart), readable: true));

        // Assert
        result.Complete.ShouldBeFalse();
        result.Identities.ShouldBe([Root]);
    }

    [Theory]
    [InlineData(null, false)]
    [InlineData("4242 (sh) S 1 2 3", true)]
    [InlineData("4242 sh S 1 2 3", true)]
    public void Root_stat_read_failure_reports_an_incomplete_observation(string? contents, bool readable)
    {
        // Arrange
        Observation observed = new([Root, Descendant], true);

        // Act
        var result = ObserveAfterStop(observed, Root, Reader(RootId, contents, readable));

        // Assert
        result.Complete.ShouldBeFalse("A failed or malformed procfs read does not establish that the root exited.");
        result.Identities.ShouldBe([Root, Descendant]);
    }

    [Fact]
    public void Unrecorded_root_reports_an_incomplete_observation()
    {
        // Arrange
        Observation observed = new([], false);

        // Act
        var result = ObserveAfterStop(observed, root: null, Reader(RootId, null, readable: true));

        // Assert
        result.Complete.ShouldBeFalse();
        result.Identities.ShouldBeEmpty();
    }
}
