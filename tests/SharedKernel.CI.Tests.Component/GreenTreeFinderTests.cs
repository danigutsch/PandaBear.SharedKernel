using SharedKernel.Processes;

namespace SharedKernel.CI.Tests.Component;

/// <summary>Guards the order of the green tree search and what it does with a failure and a cancellation.</summary>
public sealed class GreenTreeFinderTests
{
    private static readonly GreenTreeRequest Request = new(Path.GetTempPath(), "push", "merge", "check", ContextIsPrefix: false);

    [Fact]
    public async Task The_first_parent_with_the_same_tree_decides()
    {
        // Arrange
        // WHY: Both parents have the tree of the merge, so a green second parent contradicts the first one and proves nothing.
        var machine = ScriptedGitMachine.InOrder(
            new ProcessOutput(0, "merge first second\n"), new ProcessOutput(0, "tree\n"), new ProcessOutput(0, "tree\n"));
        List<string> read = [];

        // Act
        var decision = await GreenTreeFinder.Find(
            Request,
            machine,
            (commit, _) =>
            {
                read.Add(commit);
                return Task.FromResult<IReadOnlyList<CommitStatus>>([new CommitStatus("check", commit == "second" ? "success" : "failure")]);
            },
            TestContext.Current.CancellationToken);

        // Assert
        decision.ShouldBe(new GreenTreeDecision(false, "parent first has the same tree, but 'check' is 'failure' there."));
        read.ShouldBe(["first"]);
    }

    [Fact]
    public async Task A_parent_whose_tree_cannot_be_read_runs_the_job_with_a_reason_of_one_line()
    {
        // Arrange
        var machine = ScriptedGitMachine.InOrder(
            new ProcessOutput(0, "merge first\n"), new ProcessOutput(0, "tree\n"), new ProcessOutput(128, string.Empty, "fatal: bad\nobject\n"));

        // Act
        var decision = await GreenTreeFinder.Find(
            Request, machine, static (_, _) => throw new InvalidOperationException("No status is read."), TestContext.Current.CancellationToken);

        // Assert
        decision.ShouldBe(new GreenTreeDecision(
            false, "the tree is not proven green: Command failed (128): git rev-parse --verify first^{tree} fatal: bad object"));
    }

    [Fact]
    public async Task A_cancellation_is_not_a_decision()
    {
        // Arrange
        using var source = new CancellationTokenSource();
        var machine = ScriptedGitMachine.InOrder(
            new ProcessOutput(0, "merge first\n"), new ProcessOutput(0, "tree\n"), new ProcessOutput(0, "tree\n"));
        Func<Task> find = async () => await GreenTreeFinder.Find(
            Request,
            machine,
            async (_, ct) =>
            {
                await source.CancelAsync();
                ct.ThrowIfCancellationRequested();
                return [];
            },
            source.Token);

        // Act, Assert
        await find.ShouldThrow<OperationCanceledException>();
    }
}
