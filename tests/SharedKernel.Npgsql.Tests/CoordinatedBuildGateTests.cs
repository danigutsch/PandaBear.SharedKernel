using SharedKernel.IntegrationTesting;

namespace SharedKernel.Npgsql.Tests;

/// <summary>
/// Tests the coordinated build gate with applications whose build resource carries the name of Aspire's coordinated .NET build (no
/// container): two applications never build at once, the gate passes on once the builds ended rather than once the application is
/// healthy, and a start that fails or is cancelled passes it on after its teardown.
/// </summary>
public sealed class CoordinatedBuildGateTests : IDisposable
{
    private static readonly TimeSpan Bound = TimeSpan.FromMinutes(2);

    private readonly DirectoryInfo _folder = Directory.CreateTempSubdirectory("sk-build-gate-");

    [Fact]
    public async Task Two_applications_never_run_their_coordinated_builds_at_once()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var gate = new CoordinatedBuildGate();
        var first = new GatedApplication(_folder.FullName, "first");
        var second = new GatedApplication(_folder.FullName, "second");
        first.MakeReady();
        second.MakeReady();
        second.ReleaseBuild();
        var startingFirst = first.Start(gate, Bound, () => true, ct);
        await Eventually.Succeeds(_ =>
        {
            GatedApplication.ReadJournal(_folder.FullName).ShouldContain("start-first");
            return Task.CompletedTask;
        }, Bound, ct);

        // Act
        var startingSecond = second.Start(gate, Bound, () => GatedApplication.JournalHas(_folder.FullName, "end-first"), ct);
        // WHY: Without the gate the second application starts at once; give it the chance before the first build ends.
        _ = await Task.WhenAny(second.Started, Task.Delay(TimeSpan.FromSeconds(3), ct));
        first.ReleaseBuild();
        await using var firstApplication = await startingFirst.WaitAsync(Bound, ct);
        await using var secondApplication = await startingSecond.WaitAsync(Bound, ct);

        // Assert
        var secondStartedAfterFirstBuild = await second.Started;
        secondStartedAfterFirstBuild.ShouldBeTrue("the second application starts only after the first application's build ended");
        GatedApplication.ReadJournal(_folder.FullName).ShouldBe(["start-first", "end-first", "start-second", "end-second"]);
    }

    [Fact]
    public async Task The_gate_passes_on_once_the_builds_ended_not_once_the_application_is_healthy()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var gate = new CoordinatedBuildGate();
        var first = new GatedApplication(_folder.FullName, "first");
        var second = new GatedApplication(_folder.FullName, "second");
        first.ReleaseBuild();
        second.ReleaseBuild();
        second.MakeReady();
        var startingFirst = first.Start(gate, Bound, () => true, ct);
        await Eventually.Succeeds(_ =>
        {
            GatedApplication.ReadJournal(_folder.FullName).ShouldContain("end-first");
            return Task.CompletedTask;
        }, Bound, ct);

        // Act
        await using var secondApplication = await second.Start(gate, Bound, () => true, ct).WaitAsync(Bound, ct);
        var firstStillStarting = !startingFirst.IsCompleted;
        first.MakeReady();
        await using var firstApplication = await startingFirst.WaitAsync(Bound, ct);

        // Assert
        firstStillStarting.ShouldBeTrue("the first application was not healthy until the second one had started");
        GatedApplication.ReadJournal(_folder.FullName).ShouldBe(["start-first", "end-first", "start-second", "end-second"]);
    }

    [Fact]
    public async Task A_start_that_runs_out_of_time_in_its_build_passes_the_gate_on_after_its_teardown()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var gate = new CoordinatedBuildGate();
        var first = new GatedApplication(_folder.FullName, "first");
        var second = new GatedApplication(_folder.FullName, "second");
        second.ReleaseBuild();
        second.MakeReady();
        var startingFirst = first.Start(gate, TimeSpan.FromSeconds(15), () => true, ct);
        await Eventually.Succeeds(_ =>
        {
            GatedApplication.ReadJournal(_folder.FullName).ShouldContain("start-first");
            return Task.CompletedTask;
        }, Bound, ct);
        var startingSecond = second.Start(gate, Bound, () => first.Stopped.IsCompleted, ct);
        Func<Task> failedStart = async () => await startingFirst.WaitAsync(Bound, ct);

        // Act
        var timeout = await failedStart.ShouldThrow<TimeoutException>();
        await using var secondApplication = await startingSecond.WaitAsync(Bound, ct);

        // Assert
        timeout.Message.ShouldContain("Coordinated .NET builds did not end", StringComparison.Ordinal);
        timeout.Message.ShouldContain("__dotnet-project-build", StringComparison.Ordinal);
        var secondStartedAfterTeardown = await second.Started;
        secondStartedAfterTeardown.ShouldBeTrue("the failed application passes the gate on once its teardown stopped its build");
        GatedApplication.ReadJournal(_folder.FullName).ShouldBe(["start-first", "start-second", "end-second"]);
    }

    [Fact]
    public async Task A_cancelled_start_passes_the_gate_on_after_its_teardown()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        using var caller = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var gate = new CoordinatedBuildGate();
        var first = new GatedApplication(_folder.FullName, "first");
        var second = new GatedApplication(_folder.FullName, "second");
        second.ReleaseBuild();
        second.MakeReady();
        var startingFirst = first.Start(gate, Bound, () => true, caller.Token);
        await Eventually.Succeeds(_ =>
        {
            GatedApplication.ReadJournal(_folder.FullName).ShouldContain("start-first");
            return Task.CompletedTask;
        }, Bound, ct);
        var startingSecond = second.Start(gate, Bound, () => first.Stopped.IsCompleted, ct);
        Func<Task> cancelledStart = async () => await startingFirst.WaitAsync(Bound, ct);

        // Act
        await caller.CancelAsync();
        var cancellation = await cancelledStart.ShouldThrowAssignableTo<OperationCanceledException>();
        await using var secondApplication = await startingSecond.WaitAsync(Bound, ct);

        // Assert
        cancellation.CancellationToken.IsCancellationRequested.ShouldBeTrue("caller cancellation stays cancellation");
        var secondStartedAfterTeardown = await second.Started;
        secondStartedAfterTeardown.ShouldBeTrue("the cancelled application passes the gate on once its teardown stopped its build");
        GatedApplication.ReadJournal(_folder.FullName).ShouldBe(["start-first", "start-second", "end-second"]);
    }

    [Fact]
    public async Task A_start_that_runs_out_of_time_at_the_gate_fails_and_the_next_start_still_gets_its_turn()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var gate = new CoordinatedBuildGate();
        var first = new GatedApplication(_folder.FullName, "first");
        var second = new GatedApplication(_folder.FullName, "second");
        var third = new GatedApplication(_folder.FullName, "third");
        first.MakeReady();
        third.ReleaseBuild();
        third.MakeReady();
        var startingFirst = first.Start(gate, Bound, () => true, ct);
        await Eventually.Succeeds(_ =>
        {
            GatedApplication.ReadJournal(_folder.FullName).ShouldContain("start-first");
            return Task.CompletedTask;
        }, Bound, ct);
        var startingSecond = second.Start(gate, TimeSpan.FromSeconds(5), () => true, ct);
        var startingThird = third.Start(gate, Bound, () => GatedApplication.JournalHas(_folder.FullName, "end-first"), ct);
        Func<Task> waitingSecond = async () => await startingSecond.WaitAsync(Bound, ct);

        // Act
        var timeout = await waitingSecond.ShouldThrow<TimeoutException>();
        first.ReleaseBuild();
        await using var firstApplication = await startingFirst.WaitAsync(Bound, ct);
        await using var thirdApplication = await startingThird.WaitAsync(Bound, ct);

        // Assert
        timeout.Message.ShouldContain("coordinated build gate was not free", StringComparison.Ordinal);
        second.Started.IsCompleted.ShouldBeFalse("an application that never got its turn never starts");
        var thirdStartedAfterFirstBuild = await third.Started;
        thirdStartedAfterFirstBuild.ShouldBeTrue("the third application gets its turn after the first build, past the second's lost turn");
        GatedApplication.ReadJournal(_folder.FullName).ShouldBe(["start-first", "end-first", "start-third", "end-third"]);
    }

    /// <inheritdoc />
    public void Dispose() => _folder.Delete(recursive: true);
}
