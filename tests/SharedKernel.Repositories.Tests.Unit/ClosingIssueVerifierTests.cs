using Microsoft.Extensions.Time.Testing;

namespace SharedKernel.Repositories.Tests.Unit;

/// <summary>Exercises how the closing issue check ends when its source fails, waits or returns another pull request.</summary>
public sealed class ClosingIssueVerifierTests
{
    private const string Head = InMemoryIssueSource.Head;
    private static readonly ClosingIssueRequest Request = new("2", Head, LinkedLabel: null);

    [Fact]
    public async Task A_source_that_does_not_answer_ends_the_check_after_60_seconds()
    {
        // Arrange
        var time = new FakeTimeProvider();
        var source = InMemoryIssueSource.WithBody("Closes #3");
        source.BeforePullRequest = async ct =>
        {
            time.Advance(TimeSpan.FromSeconds(60));
            await Task.Delay(Timeout.InfiniteTimeSpan, ct);
        };
        using var output = new InvariantStringWriter();
        using var error = new InvariantStringWriter();

        // Act
        var exitCode = await ClosingIssueVerifier.Run(source, Request, output, error, time, TestContext.Current.CancellationToken);

        // Assert
        exitCode.ShouldBe(2);
        error.ToString().ShouldBe("The check did not finish within 60 seconds.\n");
    }

    [Fact]
    public async Task Cancellation_by_the_caller_is_not_reported_as_a_result()
    {
        // Arrange
        using var caller = new CancellationTokenSource();
        var source = InMemoryIssueSource.WithBody("Closes #3");
        source.BeforePullRequest = async ct =>
        {
            await caller.CancelAsync();
            ct.ThrowIfCancellationRequested();
        };
        using var output = new InvariantStringWriter();
        using var error = new InvariantStringWriter();
        var run = async () => await ClosingIssueVerifier.Run(source, Request, output, error, caller.Token);

        // Act
        await run.ShouldThrow<OperationCanceledException>();

        // Assert
        error.ToString().ShouldBe(string.Empty);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_failure_of_the_source_ends_the_check_with_its_message(bool timedOut)
    {
        // Arrange
        var source = InMemoryIssueSource.WithBody("Closes #3");
        source.BeforePullRequest = _ => throw (timedOut ? new TimeoutException("The forge timed out.") : new InvalidOperationException("The forge refused."));
        using var output = new InvariantStringWriter();
        using var error = new InvariantStringWriter();

        // Act
        var exitCode = await ClosingIssueVerifier.Run(source, Request, output, error, TestContext.Current.CancellationToken);

        // Assert
        exitCode.ShouldBe(2);
        error.ToString().ShouldBe(timedOut ? "The forge timed out.\n" : "The forge refused.\n");
    }

    [Theory]
    [InlineData(3, true, Head, "topic", "Title", "Pull request 2 is closed or its head commit is not the given one.")]
    [InlineData(2, true, "0123456789ABCDEF0123456789ABCDEF01234567", "topic", " ", "Pull request 2 has no title or no branch name.")]
    [InlineData(2, true, Head, "", "Title", "Pull request 2 has no title or no branch name.")]
    public async Task A_pull_request_that_is_not_the_requested_one_or_lacks_its_text_ends_the_check(
        long number, bool isOpen, string head, string branch, string title, string expectedError)
    {
        // Arrange
        var source = new InMemoryIssueSource(new PullRequestDescription(number, isOpen, head, branch, title, "Closes #3"));
        source.Issues[3] = new ReferencedIssue(3, IsOpen: true, IsPullRequest: false, []);
        using var output = new InvariantStringWriter();
        using var error = new InvariantStringWriter();

        // Act
        var exitCode = await ClosingIssueVerifier.Run(source, Request, output, error, TestContext.Current.CancellationToken);

        // Assert
        exitCode.ShouldBe(2);
        error.ToString().ShouldBe(expectedError + "\n");
        output.ToString().ShouldBe(string.Empty);
    }

    [Fact]
    public async Task A_blank_linked_label_is_an_invalid_request()
    {
        // Arrange
        var source = InMemoryIssueSource.WithBody("Closes #3");
        using var output = new InvariantStringWriter();
        using var error = new InvariantStringWriter();

        // Act
        var exitCode = await ClosingIssueVerifier.Run(source, Request with { LinkedLabel = " " }, output, error, TestContext.Current.CancellationToken);

        // Assert
        exitCode.ShouldBe(2);
        error.ToString().ShouldBe("The linked label must not be blank.\n");
    }

    [Fact]
    public async Task A_linked_label_matches_ignoring_case_and_the_message_names_it_when_nothing_is_referenced()
    {
        // Arrange
        var linked = InMemoryIssueSource.WithBody("Part of #3");
        linked.Issues[3] = new ReferencedIssue(3, IsOpen: true, IsPullRequest: false, ["Kind/Epic"]);
        var unreferenced = InMemoryIssueSource.WithBody("No reference");
        using var output = new InvariantStringWriter();
        using var error = new InvariantStringWriter();

        // Act
        var linkedExitCode = await ClosingIssueVerifier.Run(linked, Request with { LinkedLabel = "kind/epic" }, output, error, TestContext.Current.CancellationToken);
        var unreferencedExitCode = await ClosingIssueVerifier.Run(unreferenced, Request with { LinkedLabel = "kind/epic" }, output, error, TestContext.Current.CancellationToken);

        // Assert
        linkedExitCode.ShouldBe(0);
        unreferencedExitCode.ShouldBe(2);
        error.ToString().ShouldBe("Name an open issue with a closing reference such as Closes #12, or link a closed issue or one with the label kind/epic with Refs #12 or Part of #12.\n");
    }
}
