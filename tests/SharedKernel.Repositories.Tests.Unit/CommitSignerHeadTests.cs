using System.Runtime.Versioning;
using SharedKernel.Processes;

namespace SharedKernel.Repositories.Tests.Unit;

/// <summary>Tests signing the commit at the tip of a branch.</summary>
public sealed class CommitSignerHeadTests
{
    [Fact]
    public async Task A_preview_reports_the_pending_signature_and_changes_nothing()
    {
        // Arrange
        using var repository = await SigningRepository.WithUnsignedHead();
        var original = await repository.Id("HEAD");

        // Act
        var run = await repository.SignHead();

        // Assert
        run.ExitCode.ShouldBe(ToolExitCodes.Failed, run.Error);
        run.Output.ShouldContain(original, StringComparison.Ordinal);
        var head = await repository.Id("HEAD");
        head.ShouldBe(original);
    }

    [Fact]
    public async Task Applying_adds_a_signed_empty_child_and_keeps_staged_and_unstaged_work()
    {
        // Arrange
        using var repository = await SigningRepository.WithUnsignedHead();
        var original = await repository.Id("HEAD");
        await repository.WriteTracked("staged");
        await repository.Git("add", "tracked");
        await repository.WriteTracked("staged and unstaged");
        var index = await repository.Git("write-tree");

        // Act
        var run = await repository.SignHead(apply: true);

        // Assert
        run.ShouldSucceedQuietly();
        var parent = await repository.Id("HEAD^");
        parent.ShouldBe(original);
        var changes = await repository.Git("diff", "--name-only", "HEAD^", "HEAD");
        changes.ShouldBe(string.Empty, "The signed commit adds no change.");
        var message = await repository.Git("log", "-1", "--format=%s");
        message.ShouldBe("chore: attest " + original);
        await repository.Git("verify-commit", "HEAD");
        var newIndex = await repository.Git("write-tree");
        newIndex.ShouldBe(index, "Staged work stays staged.");
        var text = await File.ReadAllTextAsync(repository.TrackedFile, TestContext.Current.CancellationToken);
        text.ShouldBe("staged and unstaged");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_head_with_a_trusted_signature_needs_no_change(bool apply)
    {
        // Arrange
        using var repository = await SigningRepository.WithUnsignedHead();
        await repository.Git("commit", "--quiet", "--allow-empty", "-S", "-m", "signed");
        var signed = await repository.Id("HEAD");

        // Act
        var run = await repository.SignHead(apply);

        // Assert
        run.ShouldSucceedQuietly();
        var head = await repository.Id("HEAD");
        head.ShouldBe(signed);
    }

    [Fact]
    public async Task A_head_with_the_signature_of_another_trusted_key_needs_that_of_the_selected_key()
    {
        // Arrange
        using var repository = await SigningRepository.WithUnsignedHead();
        await repository.Git("commit", "--quiet", "--allow-empty", "-S", "-m", "signed by another key");
        var other = await repository.Id("HEAD");
        await repository.ReplaceKey();

        // Act
        var preview = await repository.SignHead();
        var applied = await repository.SignHead(apply: true);

        // Assert
        preview.ExitCode.ShouldBe(ToolExitCodes.Failed, preview.Error);
        preview.Output.ShouldContain($"\ncommit: {other}\n", StringComparison.Ordinal);
        applied.ShouldSucceedQuietly();
        var signer = await repository.Git("log", "-1", "--format=%GF");
        var expected = await repository.Fingerprint();
        expected.ShouldContain(signer, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_signature_that_the_repository_does_not_trust_leaves_the_branch_alone()
    {
        // Arrange
        using var repository = await SigningRepository.WithUnsignedHead();
        var original = await repository.Id("HEAD");
        await repository.TrustNobody();

        // Act
        var run = await repository.SignHead(apply: true);

        // Assert
        run.ShouldFail(ToolExitCodes.NoResult, "trust check");
        var head = await repository.Id("HEAD");
        head.ShouldBe(original);
    }

    [UnixFact]
    [UnsupportedOSPlatform("windows")]
    public async Task A_checkout_that_switches_while_the_key_signs_keeps_both_branches()
    {
        // Arrange
        using var repository = await SigningRepository.WithUnsignedHead();
        var original = await repository.Id("HEAD");
        await repository.SwitchDuringSignature();

        // Act
        var run = await repository.SignHead(apply: true);

        // Assert
        run.ShouldFail(ToolExitCodes.NoResult, "switched away from refs/heads/main");
        var current = await repository.Git("branch", "--show-current");
        current.ShouldBe("other");
        var main = await repository.Id("main");
        main.ShouldBe(original);
        var other = await repository.Id("other");
        other.ShouldBe(original);
    }

    [Fact]
    public async Task A_detached_head_is_refused()
    {
        // Arrange
        using var repository = await SigningRepository.WithUnsignedHead();
        await repository.Git("switch", "--quiet", "--detach");

        // Act
        var run = await repository.SignHead(apply: true);

        // Assert
        run.ShouldFail(ToolExitCodes.NoResult, "Check out the local branch to sign.");
    }

    [Fact]
    public async Task An_operator_without_a_signing_key_is_refused()
    {
        // Arrange
        using var repository = await SigningRepository.WithUnsignedHead();
        await repository.Git("config", "--global", "--unset", "user.signingkey");

        // Act
        var run = await repository.SignHead();

        // Assert
        run.ShouldFail(ToolExitCodes.NoResult, "user.signingkey");
    }

    [Fact]
    public async Task A_directory_without_a_repository_is_refused()
    {
        // Arrange
        using var repository = await SigningRepository.WithUnsignedHead();
        var directory = Directory.CreateDirectory(repository.At("elsewhere")).FullName;
        await File.WriteAllTextAsync(Path.Join(directory, ".git"), "gitdir: ./missing-repository\n", TestContext.Current.CancellationToken);

        // Act
        var run = await repository.SignHead(directory: directory);

        // Assert
        run.ShouldFail(ToolExitCodes.NoResult, "Git config failed");
        run.Error.ShouldContain("\n  | fatal: not a git repository", StringComparison.Ordinal);
    }

    [UnixFact]
    [UnsupportedOSPlatform("windows")]
    public async Task Git_receives_the_operator_configuration_but_no_token_and_no_hook_repository()
    {
        // Arrange
        using var repository = await SigningRepository.WithUnsignedHead();
        var recording = repository.RecordGit();

        // Act
        var run = await repository.SignHead(apply: true);

        // Assert
        run.ShouldSucceedQuietly();
        var environments = recording.Environments();
        environments.ShouldNotContain(static line => line.Contains(SigningRepository.TokenMarker, StringComparison.Ordinal), "Git needs no forge token.");
        environments.ShouldNotContain(static line => line.Contains("missing-hook", StringComparison.Ordinal), "A hook must not choose the repository.");
        environments.ShouldContain("GIT_CONFIG_GLOBAL=" + repository.At("operator-configuration"));
    }

    [UnixFact]
    [UnsupportedOSPlatform("windows")]
    public async Task A_git_that_does_not_finish_is_stopped()
    {
        // Arrange
        using var repository = await SigningRepository.WithUnsignedHead();
        var program = repository.At("slow-git");
        FakeExecutable.WriteScript(program, "exec sleep 60\n");
        repository.Executables.Set("git", program);
        repository.Timeout = TimeSpan.FromMilliseconds(200);

        // Act
        var run = await repository.SignHead();

        // Assert
        run.ShouldFail(ToolExitCodes.NoResult, "did not finish within 0.2 seconds");
    }

    [UnixToolsFact]
    [UnsupportedOSPlatform("windows")]
    public async Task A_git_that_floods_its_output_is_stopped()
    {
        // Arrange
        using var repository = await SigningRepository.WithUnsignedHead();
        var program = repository.At("loud-git");
        FakeExecutable.WriteScript(program, "exec yes\n");
        repository.Executables.Set("git", program);

        // Act
        var run = await repository.SignHead();

        // Assert
        run.ShouldFail(ToolExitCodes.NoResult, "limit");
    }

    [UnixToolsFact]
    [UnsupportedOSPlatform("windows")]
    public async Task What_a_failed_git_writes_is_escaped_and_bounded()
    {
        // Arrange
        using var repository = await SigningRepository.WithUnsignedHead();
        var program = repository.At("failing-git");
        FakeExecutable.WriteScript(program, "printf '\\033[31mred\\n' >&2; yes noise | head -n 20000 >&2; exit 1\n");
        repository.Executables.Set("git", program);

        // Act
        var run = await repository.SignHead();

        // Assert
        run.ShouldFail(ToolExitCodes.NoResult, "\n  | \\u001B[31mred\n");
        run.Error.Length.ShouldBeLessThan(4000);
    }

    [UnixTheory]
    [UnsupportedOSPlatform("windows")]
    [InlineData("2147483647")]
    [InlineData("1000")]
    [InlineData("-1")]
    [InlineData("two")]
    public async Task An_inherited_setting_count_out_of_range_is_refused_before_git_starts(string count)
    {
        // Arrange
        using var repository = await SigningRepository.WithUnsignedHead();
        repository.Inherit("GIT_CONFIG_COUNT", count);
        var marker = repository.At("git-ran");
        FakeExecutable.WriteMarker(repository.At("marking-git"), marker);
        repository.Executables.Set("git", repository.At("marking-git"));

        // Act
        var run = await repository.SignHead();

        // Assert
        run.ShouldFail(ToolExitCodes.NoResult, "GIT_CONFIG_COUNT");
        marker.ShouldNotExistAsFile();
    }
}
