using SharedKernel.Processes;

namespace SharedKernel.Repositories.Tests.Unit;

/// <summary>Tests that a preview shows its details completely and in a form that they cannot imitate.</summary>
public sealed class CommitSignerPreviewTests
{
    [Fact]
    public async Task The_details_of_a_branch_have_a_fixed_order()
    {
        // Arrange
        using var repository = await SigningRepository.WithPublishedTopic();
        await repository.AddUpstream();

        // Act
        var run = await repository.SignBranch(baseRevision: "upstream/main");

        // Assert
        var labels = run.Output.Split('\n').Where(static line => !line.StartsWith("  | ", StringComparison.Ordinal) && line.Contains(": ", StringComparison.Ordinal))
            .Select(static line => line.Split(": ")[0]).ToArray();
        labels.ShouldBe([
            "push address", "base address", "preview", "branch", "base", "base address", "push remote", "push target", "tracking reference", "remote commit", "author",
            "author date", "commit", "tree", "parent", "push address", "committer", "key", "key format", "preview", "review",
        ]);
        run.Output.ShouldContain("\ntracking reference: refs/remotes/origin/topic\n", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Another_tracking_reference_than_the_reviewed_one_is_refused()
    {
        // Arrange
        using var repository = await SigningRepository.WithPublishedTopic();
        var review = await repository.ReviewBranch();
        await repository.Git("config", "remote.origin.fetch", "+refs/heads/topic:refs/remotes/origin/another");
        await repository.Git("update-ref", "refs/remotes/origin/another", "HEAD");

        // Act
        var run = await repository.SignBranch(apply: true, review: review);

        // Assert
        run.ShouldNeedAnotherReview();
        await repository.ShouldHaveUnchangedTopic();
    }

    [Fact]
    public async Task The_addresses_are_named_before_a_connection_that_fails()
    {
        // Arrange
        using var repository = await SigningRepository.WithPublishedTopic();
        var address = await repository.AddUpstream();
        Directory.Move(repository.Origin, repository.At("moved.git"));

        // Act
        var run = await repository.SignBranch(baseRevision: "upstream/main");

        // Assert
        run.ShouldFail(ToolExitCodes.NoResult, "Git ls-remote failed");
        run.Output.ShouldBe($"push address: {repository.Address}\nbase address: {address}\n");
    }

    [Theory]
    [InlineData("  key: SHA256:planted", "\\u0020\\u0020key: SHA256:planted")]
    [InlineData("Eve    key: planted", "Eve \\u0020\\u0020\\u0020key: planted")]
    [InlineData("Eve\u00a0\u3000\u2800key: planted", "Eve\\u00A0\\u3000\\u2800key: planted")]
    [InlineData("Eve \\u0020 name", "Eve \\\\u0020 name")]
    public void Blank_text_in_a_detail_cannot_push_the_rest_to_another_line(string value, string expected)
    {
        // Act
        var line = SigningPreview.Describe("author", value);

        // Assert
        line.ShouldBe("author: " + expected);
    }

    [Fact]
    public void A_long_detail_is_cut_at_a_whole_character_with_a_visible_marker()
    {
        // Arrange
        var fits = new string('a', 200);
        var escaped = new string('a', 197) + "\u202e";

        // Act
        string[] lines = [SigningPreview.Describe("author", fits), SigningPreview.Describe("author", fits + "b"), SigningPreview.Describe("author", escaped)];

        // Assert
        lines.ShouldBe(["author: " + fits, "author: " + fits + "\\... (cut, 201 characters)", "author: " + new string('a', 197) + "\\... (cut, 198 characters)"]);
    }

    [Fact]
    public async Task A_cut_detail_is_reviewed_as_a_whole()
    {
        // Arrange
        using var repository = await SigningRepository.WithUnsignedHead();
        var name = new string('n', 300);
        await repository.Git("config", "user.name", name + "1");

        // Act
        var first = await repository.SignHead();
        var review = await repository.ReviewHead();
        await repository.Git("config", "user.name", name + "2");
        var second = await repository.SignHead();
        var applied = await repository.SignHead(apply: true, review: review);

        // Assert
        var lines = first.Output.Split('\n');
        lines.ShouldContain("committer: " + name[..200] + "\\... (cut, 328 characters)");
        second.Output.Split('\n').ShouldContain("committer: " + name[..200] + "\\... (cut, 328 characters)");
        applied.ShouldNeedAnotherReview();
    }
}
