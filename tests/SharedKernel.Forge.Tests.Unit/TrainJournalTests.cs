namespace SharedKernel.Forge.Tests.Unit;

/// <summary>Guards the lock of a clone, what a running train publishes, and what a second train reports.</summary>
[Trait(TestTraitNames.CapabilityName, "Forge")]
public sealed class TrainJournalTests
{
    [Fact]
    public async Task A_train_publishes_each_round_and_records_how_it_ended()
    {
        // Arrange
        using var directory = new TemporaryDirectory();
        var journal = new TrainJournal(directory.Path);
        var scenario = new TrainScenario { Journal = journal };
        scenario.Forge.Add(1, state: "pending");
        TrainRound? published = null;
        scenario.Forge.Fault = call =>
        {
            published = call == "list" ? journal.ReadRound() ?? published : published;
            return null;
        };

        // Act
        var result = await scenario.RunTrain(TestContext.Current.CancellationToken);
        await scenario.RunTrain(TestContext.Current.CancellationToken);

        // Assert
        result.QueueEmptied.ShouldBeFalse();
        var row = published.ShouldNotBeNull().Queue.ShouldHaveSingleItem();
        row.ShouldBe(new TrainRoundRow(1, "feat/1", "sha1", "pending", 0));
        journal.ReadRound().ShouldBeNull("the round says what a running train does, and this one ended");
        journal.ReadEnd().ShouldNotBeNull().Queue.ShouldBe([1L]);
        scenario.Lines.ShouldContain("waiting on rounds: #1(pending,0b)");
        scenario.Lines.ShouldContain("deadline reached with the queue still open (forge hiccups retried: 0)");
        scenario.Lines.ShouldContain("the last train ended 0m ago with 1 pull request(s) still queued: #1");
    }

    [Fact]
    public async Task A_second_train_starts_nothing_and_reports_what_the_running_one_does()
    {
        // Arrange
        using var directory = new TemporaryDirectory();
        var journal = new TrainJournal(directory.Path);
        var scenario = new TrainScenario { Journal = journal };
        scenario.Forge.Add(1);
        var now = scenario.Time.GetUtcNow();
        using var held = journal.TryLock();
        journal.Publish(new TrainRound(
            42,
            now.AddMinutes(30),
            now.AddSeconds(-20),
            [new TrainRoundRow(1, "feat/1", "sha1", "success", 0), new TrainRoundRow(2, "feat/2", "sha2", "pending", 1), new TrainRoundRow(3, "feat/3", "sha3", "success", 2), new TrainRoundRow(4, "feat/4", "sha4", "pending", 0)],
            [1],
            new TrainRoundCandidate(9, "train/candidate-2", [2]),
            3,
            [new TrainRoundPark(5, "feat/5", "sha5", "conflicts with its base")],
            [new TrainRoundPark(6, "feat/6", string.Empty, "the branch stayed")]));

        // Act
        var result = await scenario.RunTrain(TestContext.Current.CancellationToken);

        // Assert
        held.ShouldNotBeNull();
        result.Joined.ShouldBeTrue();
        result.Succeeded.ShouldBeTrue("no park is about this worktree");
        scenario.Forge.Calls.ShouldBeEmpty("two trains re-sync the same branches");
        scenario.Lines.Skip(2).ShouldBe(
        [
            "running train: process 42, 30 min before it gives up, last round 20s ago",
            "  #1 feat/1 (success, 0 behind): merging",
            "  #2 feat/2 (pending, 1 behind): in candidate #9",
            "  #3 feat/3 (success, 2 behind): re-syncing",
            "  #4 feat/4 (pending, 0 behind): waiting on its round",
            "  STRANDED #6 feat/6: the branch stayed",
            "  PARKED #5 feat/5: conflicts with its base",
        ]);
    }

    [Fact]
    public async Task A_second_train_says_so_when_the_running_one_has_published_no_round()
    {
        // Arrange
        using var directory = new TemporaryDirectory();
        var journal = new TrainJournal(directory.Path);
        var scenario = new TrainScenario { Journal = journal };
        using var held = journal.TryLock();

        // Act
        var result = await scenario.RunTrain(TestContext.Current.CancellationToken);

        // Assert
        held.ShouldNotBeNull();
        result.Joined.ShouldBeTrue();
        scenario.Lines[^1].ShouldBe("It has published no round yet: give it a minute, then ask again.");
    }

    [Fact]
    public async Task A_park_on_the_branch_of_this_worktree_is_work_that_the_caller_owes()
    {
        // Arrange
        using var clone = await ForgeClone.Create(TestContext.Current.CancellationToken);
        var train = new MergeTrain(new FakeForge(), clone.Clone.RootPath, Rows.Policy);
        var log = await train.LogPath(TestContext.Current.CancellationToken);
        var journal = new TrainJournal(Path.GetDirectoryName(log).ShouldNotBeNull());
        var idle = await train.IsRunning(TestContext.Current.CancellationToken);
        using var held = journal.TryLock();
        journal.Publish(new TrainRound(42, TimeProvider.System.GetUtcNow().AddMinutes(30), TimeProvider.System.GetUtcNow(), [], [], null, null, [new TrainRoundPark(5, "main", "sha5", "conflicts with its base")], []));
        List<string> lines = [];

        // Act
        var result = await train.Run(TrainScenario.TenRounds, lines.Add, TestContext.Current.CancellationToken);

        // Assert
        idle.ShouldBeFalse();
        var running = await train.IsRunning(TestContext.Current.CancellationToken);
        running.ShouldBeTrue();
        Path.GetFileName(log).ShouldBe("merge-train.log");
        result.OwesWork.ShouldBeTrue();
        result.Succeeded.ShouldBeFalse();
        lines.ShouldContain("  PARKED #5 main: conflicts with its base   <- this worktree");
        lines[^1].ShouldBe("Resolve it here and push. A park is about the head it was measured on, so the running train judges the pull request again as soon as its head moves.");
    }

    [Fact]
    public async Task A_train_on_a_clone_with_an_empty_queue_ends_at_once()
    {
        // Arrange
        using var clone = await ForgeClone.Create(TestContext.Current.CancellationToken);
        var train = new MergeTrain(new FakeForge(), clone.Clone.RootPath, Rows.Policy);
        List<string> lines = [];

        // Act
        var result = await train.Run(TrainScenario.TenRounds, lines.Add, TestContext.Current.CancellationToken);

        // Assert
        result.Succeeded.ShouldBeTrue();
        lines.ShouldBe(["queue clear (parked: [], forge hiccups retried: 0)", "FINISHED parked=[] stranded=[] queue_emptied=True"]);
    }

    [Fact]
    public async Task A_train_without_a_clone_has_no_log_and_never_counts_as_running()
    {
        // Arrange
        var train = new TrainScenario().Train();

        // Act
        var running = await train.IsRunning(TestContext.Current.CancellationToken);
        var exception = await ShouldAssertionExtensions.ShouldThrow<InvalidOperationException>(async () => await train.LogPath(TestContext.Current.CancellationToken));

        // Assert
        running.ShouldBeFalse();
        exception.Message.ShouldBe("The train has no clone to keep a log in.");
    }
}
