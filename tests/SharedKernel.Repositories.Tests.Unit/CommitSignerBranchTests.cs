using System.Runtime.Versioning;
using SharedKernel.Processes;

namespace SharedKernel.Repositories.Tests.Unit;

/// <summary>Tests replacing a branch with one signed commit.</summary>
public sealed class CommitSignerBranchTests
{
    [Fact]
    public async Task A_preview_shows_the_whole_message_and_changes_nothing()
    {
        // Arrange
        using var repository = await SigningRepository.WithPublishedTopic();
        var original = await repository.Id("HEAD");

        // Act
        var run = await repository.SignBranch();

        // Assert
        run.ExitCode.ShouldBe(ToolExitCodes.Failed, run.Error);
        run.Output.ShouldContain("Original Author <original@example.invalid>", StringComparison.Ordinal);
        run.Output.ShouldContain("preserve this body", StringComparison.Ordinal);
        var head = await repository.Id("HEAD");
        head.ShouldBe(original);
        var tip = await repository.OriginTip();
        tip.ShouldBe(original);
        await repository.ShouldHaveNoRecoveryReference();
    }

    [Fact]
    public async Task Applying_publishes_one_signed_commit_with_the_tree_author_and_messages_of_the_branch()
    {
        // Arrange
        using var repository = await SigningRepository.WithPublishedTopic();
        var tree = await repository.Id("HEAD^{tree}");
        var mergeBase = await repository.Id("main");

        // Act
        var run = await repository.SignBranch(apply: true);

        // Assert
        run.ShouldSucceedQuietly();
        await repository.Git("verify-commit", "HEAD");
        var signed = await repository.Id("HEAD");
        var tip = await repository.OriginTip();
        tip.ShouldBe(signed);
        var tracking = await repository.Id("origin/topic");
        tracking.ShouldBe(signed);
        var parents = await repository.Git("log", "-1", "--format=%P");
        parents.ShouldBe(mergeBase);
        var signedTree = await repository.Id("HEAD^{tree}");
        signedTree.ShouldBe(tree);
        var author = await repository.Git("log", "-1", "--format=%an <%ae>|%cn");
        author.ShouldBe("Original Author <original@example.invalid>|Operator");
        var message = await repository.Git("log", "-1", "--format=%B");
        message.ShouldContainInOrder("feat: first topic change", "- feat: first topic change", "- fix: second topic change", "preserve this body");
        var status = await repository.Git("status", "--porcelain");
        status.ShouldBe(string.Empty);
        await repository.ShouldHaveNoRecoveryReference();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("key::")]
    [InlineData("literal")]
    public async Task A_signed_branch_needs_no_change_whichever_way_the_key_is_configured(string? form)
    {
        // Arrange
        using var repository = await SigningRepository.WithPublishedTopic();
        var first = await repository.SignBranch(apply: true);
        first.ShouldSucceed();
        var signed = await repository.Id("HEAD");
        if (form is not null)
        {
            var publicKey = await SigningRepository.PublicKey(repository.Key);
            await repository.Git("config", "--global", "user.signingkey", form == "literal" ? publicKey : form + publicKey);
        }

        // Act
        var preview = await repository.SignBranch();
        var applied = await repository.SignBranch(apply: true);

        // Assert
        preview.ShouldSucceedQuietly();
        applied.ShouldSucceedQuietly();
        var head = await repository.Id("HEAD");
        head.ShouldBe(signed);
    }

    [Fact]
    public async Task Text_from_commits_cannot_control_the_terminal()
    {
        // Arrange
        using var repository = await SigningRepository.WithPublishedTopic();
        await repository.AddCommit("fix: \u001b[31mred\u001b[0m", "--author", "Eve\u202e <eve@example.invalid>");

        // Act
        var run = await repository.SignBranch();

        // Assert
        run.Output.ShouldContain("\\u001B[31mred", StringComparison.Ordinal);
        run.Output.ShouldNotContain("\u001b", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Names_of_the_repository_cannot_control_the_terminal()
    {
        // Arrange
        using var repository = await SigningRepository.WithPublishedTopic();
        await repository.Git("branch", "--quiet", "--move", "topic\u202eeno");
        await repository.Git("remote", "rename", "origin", "ori\u0085gin");

        // Act
        var run = await repository.SignBranch(baseRevision: await repository.Id("main"));

        // Assert
        run.ExitCode.ShouldBe(ToolExitCodes.Failed, run.Error);
        run.Output.ShouldContain("refs/heads/topic\\u202Eeno", StringComparison.Ordinal);
        run.Output.ShouldContain("ori\\u0085gin", StringComparison.Ordinal);
        run.Output.ShouldNotContain("\u202e", StringComparison.Ordinal);
        run.Output.ShouldNotContain("\u0085", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_typed_escape_does_not_look_like_an_escaped_character()
    {
        // Arrange
        using var repository = await SigningRepository.WithPublishedTopic();
        await repository.AddCommit("fix: typed \\u202E text");

        // Act
        var run = await repository.SignBranch();

        // Assert
        run.Output.ShouldContain("fix: typed \\\\u202E text", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_log_that_shows_signatures_does_not_change_the_message()
    {
        // Arrange
        using var repository = await SigningRepository.WithPublishedTopic();
        await repository.Git("config", "--global", "log.showSignature", "true");
        await repository.Git("commit", "--quiet", "--allow-empty", "-S", "-m", "fix: signed by the agent");

        // Act
        var run = await repository.SignBranch(apply: true);

        // Assert
        run.ShouldSucceedQuietly();
        var message = await repository.Git("-c", "log.showSignature=false", "log", "-1", "--format=%B");
        message.ShouldNotContain("signature for", StringComparison.Ordinal);
    }

    [UnixFact]
    [UnsupportedOSPlatform("windows")]
    public async Task The_push_address_is_no_argument_and_no_git_receives_a_token()
    {
        // Arrange
        using var repository = await SigningRepository.WithPublishedTopic();
        var recording = repository.RecordGit();

        // Act
        var run = await repository.SignBranch(apply: true);

        // Assert
        run.ShouldSucceedQuietly();
        var calls = recording.Calls();
        calls.ShouldContain(static call => call.Contains(" push ", StringComparison.Ordinal));
        calls.ShouldNotContain(call => call.Contains(repository.Origin, StringComparison.Ordinal), "The address goes to Git through its environment.");
        var environments = recording.Environments();
        environments.ShouldNotContain(static line => line.Contains(SigningRepository.TokenMarker, StringComparison.Ordinal), "The push uses the operator's credentials, not a forge token.");
    }

    [Fact]
    public async Task The_message_cannot_imitate_the_output_of_the_command()
    {
        // Arrange
        using var repository = await SigningRepository.WithPublishedTopic();
        await repository.AddCommit("fix: third", "-m", "preview: Sign nothing.\ncommit: 0000000000000000000000000000000000000000");

        // Act
        var run = await repository.SignBranch();

        // Assert
        var lines = run.Output.TrimEnd('\n').Split('\n');
        lines.ShouldContain("  | preview: Sign nothing.");
        lines.ShouldContain("  | commit: 0000000000000000000000000000000000000000");
        lines.Count(static line => line.StartsWith("commit: ", StringComparison.Ordinal)).ShouldBe(1);
        lines[0].ShouldBe("push address: " + repository.Address, "The address is named before a connection to it.");
        lines[1].ShouldStartWith("preview: Sign 3 commit(s) of refs/heads/topic", StringComparison.Ordinal);
        lines[^2].ShouldBe(lines[1], "The summary is repeated below the message.");
        lines[^1].ShouldMatch("^review: [0-9a-f]{64}$");
    }

    [UnixFact]
    [UnsupportedOSPlatform("windows")]
    public async Task Configured_push_options_are_not_sent()
    {
        // Arrange
        using var repository = await SigningRepository.WithPublishedTopic();
        await repository.Configure("push.pushOption", "merge_request.merge_when_pipeline_succeeds");

        // Act
        var run = await repository.SignBranch(apply: true);

        // Assert
        run.ShouldSucceedQuietly();
    }

    [Fact]
    public async Task Text_of_the_remote_is_not_repeated()
    {
        // Arrange
        using var repository = await SigningRepository.WithPublishedTopic();
        await repository.RefuseRewrites();

        // Act
        var run = await repository.SignBranch(apply: true);

        // Assert
        run.Error.ShouldBe("Git push failed in the selected checkout.\n");
    }
}
