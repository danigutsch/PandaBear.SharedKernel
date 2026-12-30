using System.Text.Json;

namespace SharedKernel.GitHubApp.Tests.Unit;

/// <summary>Tests how <see cref="BranchPublisher"/> publishes a commit with an executable file.</summary>
[Trait(TestTraitNames.CapabilityName, "GitHubApp")]
public sealed class ExecutablePublishTests
{
    private static readonly PlannedCommit Script = new("l1", "ci: script", "Body.", [
        new FileChange("run.sh", "run") { IsExecutable = true, WasExecutable = true },
        new FileChange("plain.txt", "plain") { WasExecutable = true },
        new FileChange("logo.png", "binary"),
        new FileChange("old.sh", null) { WasExecutable = true },
    ])
    {
        TreeId = "new-tree",
    };

    [Fact]
    public async Task The_modes_reach_the_tree_and_the_branch_moves_from_the_expected_commit()
    {
        // Arrange
        var github = new FakeGitHub { BranchHead = FakeGitHub.BaseOid };

        // Act
        var published = await SingleCommitPublish.Run(github, Script);

        // Assert
        published.ShouldBe([new PublishedCommit("l1", FakeGitHub.DatabaseCommit)]);
        using var tree = SingleCommitPublish.Body(github, "/repos/o/r/git/trees");
        tree.RootElement.GetProperty("base_tree").GetString().ShouldBe("base-tree");
        var entries = tree.RootElement.GetProperty("tree").EnumerateArray().Select(static entry => $"{entry.GetProperty("path")} {entry.GetProperty("mode")} {(entry.TryGetProperty("content", out var text) ? "text " + text : "id " + entry.GetProperty("sha"))}");
        entries.ShouldBe(["old.sh 100755 id ", "run.sh 100755 text run", "plain.txt 100644 text plain", "logo.png 100644 id binary"]);
        using var file = SingleCommitPublish.Body(github, "/repos/o/r/git/blobs");
        file.RootElement.GetProperty("content").GetString().ShouldBe("/wA=");
        using var commit = SingleCommitPublish.Body(github, "/repos/o/r/git/commits");
        commit.RootElement.GetRawText().ShouldBe($$"""{"message":"ci: script\n\nBody.","tree":"new-tree","parents":["{{FakeGitHub.BaseOid}}"]}""");
        using var move = JsonDocument.Parse(github.BranchRemovals().ShouldHaveSingleItem().Body!);
        var update = move.RootElement.GetProperty("variables").GetProperty("input").GetProperty("refUpdates")[0];
        update.GetProperty("beforeOid").GetString().ShouldBe(FakeGitHub.BaseOid);
        update.GetProperty("afterOid").GetString().ShouldBe(FakeGitHub.DatabaseCommit);
    }

    [Theory]
    [InlineData(false, "new-tree", "GitHub did not sign the commit l1")]
    [InlineData(true, "local-tree", "GitHub made other files than those of the commit l1")]
    public async Task A_commit_that_is_not_signed_or_differs_never_reaches_the_branch(bool verified, string localTree, string expected)
    {
        // Arrange
        var github = new FakeGitHub { BranchHead = FakeGitHub.BaseOid, Signed = verified };

        // Act
        Func<Task> publish = async () => await SingleCommitPublish.Run(github, Script with { TreeId = localTree });
        var exception = await publish.ShouldThrow<PublishFailedException>();

        // Assert
        exception.Message.ShouldContain(expected, StringComparison.Ordinal);
        github.BranchRemovals().ShouldBeEmpty();
    }

    [Theory]
    [InlineData("""{"errors":[{"type":"UNPROCESSABLE","message":"ghs_secrettoken"}]}""", "rejected the commit l1 with UNPROCESSABLE.")]
    [InlineData("""{"data":{"updateRefs":null}}""", "did not confirm that the branch moved to the commit l1.")]
    public async Task A_branch_that_does_not_move_fails_the_run(string answer, string expected)
    {
        // Arrange
        var github = new FakeGitHub { BranchHead = FakeGitHub.BaseOid, UpdateRefsAnswer = answer };

        // Act
        Func<Task> publish = async () => await SingleCommitPublish.Run(github, Script);
        var exception = await publish.ShouldThrow<PublishFailedException>();

        // Assert
        exception.Message.ShouldContain(expected, StringComparison.Ordinal);
        exception.Message.ShouldNotContain(FakeGitHub.Secret, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_run_that_is_canceled_before_its_first_commit_removes_the_branch_it_created()
    {
        // Arrange
        var github = new FakeGitHub
        {
            OnRequest = static request =>
            {
                if (request.PathAndQuery.EndsWith("/git/trees", StringComparison.Ordinal))
                {
                    throw new OperationCanceledException(new CancellationToken(canceled: true));
                }
            },
        };
        using var client = github.CreateClient();
        using var source = new CancellationTokenSource();
        var publisher = new BranchPublisher(client, FakeGitHub.Secret, BranchTarget.Create("o/r", "feature/x"));

        // Act
        Func<Task> publish = async () => await publisher.Publish(FakeGitHub.BaseOid, [Script], async (_, _) =>
        {
            await source.CancelAsync();
            return [1];
        }, source.Token);
        _ = await publish.ShouldThrow<OperationCanceledException>();

        // Assert
        using var removal = JsonDocument.Parse(github.BranchRemovals().ShouldHaveSingleItem().Body!);
        removal.RootElement.GetProperty("variables").GetProperty("input").GetProperty("refUpdates")[0].GetProperty("afterOid").GetString().ShouldBe(new string('0', 40));
    }

    [Fact]
    public async Task Removing_an_executable_file_needs_no_modes()
    {
        // Arrange
        var github = new FakeGitHub { BranchHead = FakeGitHub.BaseOid };

        // Act
        var published = await SingleCommitPublish.Run(github, new PlannedCommit("l1", "chore: remove", null, [new FileChange("old.sh", null) { WasExecutable = true }]));

        // Assert
        published.ShouldBe([new PublishedCommit("l1", FakeGitHub.RemoteOid(0))]);
        github.Calls(HttpMethod.Post, "/repos/o/r/git/trees").ShouldBeEmpty();
    }
}
