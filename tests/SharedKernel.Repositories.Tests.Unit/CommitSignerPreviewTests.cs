using System.Runtime.Versioning;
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

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task The_addresses_are_named_before_a_connection_that_fails(bool apply)
    {
        // Arrange
        using var repository = await SigningRepository.WithPublishedTopic();
        var address = await repository.AddUpstream();
        var review = apply ? await repository.ReviewBranch("upstream/main") : null;
        Directory.Move(repository.Origin, repository.At("moved.git"));

        // Act
        var run = await repository.SignBranch(apply, "upstream/main", review);

        // Assert
        run.ShouldFail(ToolExitCodes.NoResult, "Git ls-remote failed");
        run.Output.ShouldBe($"push address: {repository.Address}\nbase address: {address}\n");
    }

    [Theory]
    [InlineData("  key: SHA256:planted", "\\u0020\\u0020key: SHA256:planted")]
    [InlineData("Eve    key: planted", "Eve \\u0020\\u0020\\u0020key: planted")]
    [InlineData("Eve\u00a0\u3000\u2800key: planted", "Eve\\u00A0\\u3000\\u2800key: planted")]
    [InlineData("Eve \\u0020 name", "Eve \\\\u0020 name")]
    [InlineData("Eve ", "Eve\\u0020")]
    [InlineData("Eve  ", "Eve \\u0020")]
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

    [Theory]
    [InlineData("branch")]
    [InlineData("base")]
    [InlineData("base address")]
    [InlineData("push remote")]
    [InlineData("push target")]
    [InlineData("push address")]
    [InlineData("tracking reference")]
    [InlineData("remote commit")]
    [InlineData("commit")]
    [InlineData("tree")]
    [InlineData("parent")]
    [InlineData("key")]
    [InlineData("key format")]
    [InlineData("committer")]
    public void A_detail_that_says_what_is_signed_or_where_it_goes_is_never_cut(string label)
    {
        // Arrange
        var value = new string('a', 300);

        // Act
        var line = SigningPreview.Describe(label, value + "\u202e");

        // Assert
        line.ShouldBe($"{label}: {value}\\u202E");
    }

    [Fact]
    public async Task An_address_at_the_limit_is_shown_as_a_whole()
    {
        // Arrange
        using var repository = await SigningRepository.WithPublishedTopic();
        var address = repository.AddressOfLength(200);
        await repository.Git("remote", "set-url", "origin", address);

        // Act
        var run = await repository.SignBranch();

        // Assert
        run.ExitCode.ShouldBe(ToolExitCodes.Failed, run.Error);
        run.Output.ShouldStartWith($"push address: {address}\n", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("origin", "The push address of the upstream is too long to review")]
    [InlineData("upstream", "The address of the remote upstream is too long to review")]
    public async Task An_address_over_the_limit_is_refused(string remote, string expected)
    {
        // Arrange
        using var repository = await SigningRepository.WithPublishedTopic();
        await repository.AddUpstream();
        await repository.Git("remote", "set-url", remote, repository.AddressOfLength(201));

        // Act
        var run = await repository.SignBranch(baseRevision: "upstream/main");

        // Assert
        run.ShouldFail(ToolExitCodes.NoResult, expected);
        run.Output.ShouldBe(string.Empty, "No remote is contacted, so no address is named.");
    }

    [Theory]
    [InlineData("branch.topic.merge", "refs/heads/", "push target")]
    [InlineData("remote.origin.fetch", "+refs/heads/topic:refs/remotes/origin/", "tracking reference")]
    public async Task A_destination_over_the_limit_is_refused(string setting, string prefix, string label)
    {
        // Arrange
        using var repository = await SigningRepository.WithPublishedTopic();
        await repository.Git("config", setting, prefix + new string('n', 200));

        // Act
        var run = await repository.SignBranch();

        // Assert
        run.ShouldFail(ToolExitCodes.NoResult, $"The {label} is too long to review");
        run.Output.ShouldBe(string.Empty);
    }

    [Fact]
    public async Task A_push_remote_over_the_limit_is_refused()
    {
        // Arrange
        using var repository = await SigningRepository.WithPublishedTopic();
        var remote = new string('r', 201);
        await repository.Git("config", $"remote.{remote}.url", repository.Address);
        await repository.Git("config", $"remote.{remote}.fetch", "+refs/heads/*:refs/remotes/origin/*");
        await repository.Git("config", "branch.topic.remote", remote);

        // Act
        var run = await repository.SignBranch();

        // Assert
        run.ShouldFail(ToolExitCodes.NoResult, "The push remote is too long to review");
    }

    [UnixFact]
    public async Task A_branch_over_the_limit_is_refused()
    {
        // Arrange
        using var repository = await SigningRepository.WithPublishedTopic();
        await repository.Git("symbolic-ref", "HEAD", "refs/heads/" + new string('n', 200));

        // Act
        var head = await repository.SignHead();
        var branch = await repository.SignBranch();

        // Assert
        head.ShouldFail(ToolExitCodes.NoResult, "The branch is too long to review");
        branch.ShouldFail(ToolExitCodes.NoResult, "The branch is too long to review");
    }

    [UnixFact]
    [UnsupportedOSPlatform("windows")]
    public async Task A_base_over_the_limit_is_refused()
    {
        // Arrange
        using var repository = await SigningRepository.WithPublishedTopic();
        var name = new string('n', 200);
        await repository.Git("update-ref", "refs/remotes/origin/" + name, "main");

        // Act
        var run = await repository.SignBranch(baseRevision: "origin/" + name);

        // Assert
        run.ShouldFail(ToolExitCodes.NoResult, "The base is too long to review");
    }

    [Fact]
    public async Task A_cut_author_is_reviewed_as_a_whole()
    {
        // Arrange
        var name = new string('n', 300);
        SigningReview first = new("sign", "summary", [("author", name + "1")], "message");
        SigningReview second = new("sign", "summary", [("author", name + "2")], "message");
        using var firstOutput = new InvariantStringWriter();
        using var secondOutput = new InvariantStringWriter();

        // Act
        await first.Write(firstOutput, apply: true, TestContext.Current.CancellationToken);
        await second.Write(secondOutput, apply: true, TestContext.Current.CancellationToken);

        // Assert
        firstOutput.ToString().ShouldContain("author: " + name[..200] + "\\... (cut, 301 characters)\n", StringComparison.Ordinal);
        secondOutput.ToString().ShouldBe(firstOutput.ToString());
        second.Value.ShouldNotBe(first.Value);
    }

    [Theory]
    [InlineData(200, "n")]
    [InlineData(195, "\u202e")]
    public async Task A_committer_over_the_limit_is_refused_and_never_cut(int length, string last)
    {
        // Arrange
        const string address = " <operator@example.invalid>";
        using var repository = await SigningRepository.WithPublishedTopic();
        var fits = new string('n', length - address.Length - 1);

        // Act
        await repository.Configure("user.name", fits + last);
        var accepted = await repository.SignHead();
        await repository.Configure("user.name", fits + "n" + last);
        var head = await repository.SignHead();
        var branch = await repository.SignBranch();

        // Assert
        accepted.ExitCode.ShouldBe(ToolExitCodes.Failed, accepted.Error);
        accepted.Output.ShouldContain($"\ncommitter: {fits}{(last == "n" ? last : "\\u202E")}{address}\n", StringComparison.Ordinal);
        head.ShouldFail(ToolExitCodes.NoResult, "The committer is too long to review: it has 201 characters, and at most 200 are accepted.");
        branch.ShouldFail(ToolExitCodes.NoResult, "The committer is too long to review");
    }

    [Fact]
    public async Task Status_lines_escape_unusual_blanks_in_names()
    {
        // Arrange
        using var repository = await SigningRepository.WithPublishedTopic();
        await repository.Git("branch", "--quiet", "--move", "topic\u3000name");
        await repository.Git("remote", "rename", "origin", "ori\u00a0gin");
        var mergeBase = await repository.Id("main");
        var tracking = Path.Join(repository.Checkout, ".git", "refs", "remotes", "ori\u00a0gin");
        Directory.CreateDirectory(tracking);
        await File.WriteAllTextAsync(Path.Join(tracking, "topic.lock"), string.Empty, TestContext.Current.CancellationToken);

        // Act
        var published = await repository.SignBranch(apply: true, baseRevision: mergeBase);
        var signed = await repository.SignHead();

        // Assert
        published.Output.ShouldContain("Fetch ori\\u00A0gin to refresh", StringComparison.Ordinal);
        signed.Output.ShouldStartWith("Nothing to sign: refs/heads/topic\\u3000name is at ", StringComparison.Ordinal);
    }
}
