using System.Runtime.Versioning;
using SharedKernel.Processes;

namespace SharedKernel.Repositories.Tests.Unit;

/// <summary>Tests that every step works on the repository that was checked, whichever layout it has.</summary>
public sealed class CommitSignerCheckoutTests
{
    [UnixTheory]
    [UnsupportedOSPlatform("windows")]
    [InlineData("nested", false)]
    [InlineData("nested", true)]
    [InlineData("topic checkout/nested", false)]
    [InlineData("topic checkout/nested", true)]
    public async Task A_second_repository_that_the_configured_working_tree_leads_to_starts_no_program(string directory, bool apply)
    {
        // Arrange
        using var repository = await SigningRepository.WithPublishedTopic();
        var signed = await repository.SignBranch(apply: true);
        signed.ShouldSucceed();
        var head = await repository.Id("HEAD");
        var marker = await repository.PlantNestedRepository(repository.At(directory));

        // Act
        await repository.SignHead(apply);
        await repository.SignBranch(apply);

        // Assert
        marker.ShouldNotExistAsFile();
        var tip = await repository.OriginTip();
        tip.ShouldBe(head);
        await repository.ShouldStillBeAt(head);
    }

    [UnixTheory]
    [UnsupportedOSPlatform("windows")]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_second_repository_around_the_checkout_starts_no_program(bool apply)
    {
        // Arrange
        using var repository = await SigningRepository.WithUnsignedHead();
        await repository.Git("commit", "--quiet", "--allow-empty", "-S", "-m", "signed");
        var inner = repository.At("outer/inner");
        await repository.Git("clone", "--quiet", repository.Checkout, inner);
        var marker = await repository.PlantNestedRepository(repository.At("outer"), inner);

        // Act
        var run = await repository.SignHead(apply, directory: inner);

        // Assert
        marker.ShouldNotExistAsFile();
        run.ShouldSucceedQuietly();
    }

    [Fact]
    public async Task A_linked_worktree_is_signed()
    {
        // Arrange
        using var repository = await SigningRepository.WithPublishedTopic();
        var linked = repository.At("linked checkout");
        await repository.Git("worktree", "add", "--quiet", "-b", "linked", linked);
        var topic = await repository.Id("HEAD");

        // Act
        var run = await repository.SignHead(apply: true, directory: linked);

        // Assert
        run.ShouldSucceedQuietly();
        await repository.Git("verify-commit", "linked");
        var current = await repository.Id("topic");
        current.ShouldBe(topic, "The branch of the main checkout stays as it is.");
    }

    [Fact]
    public async Task A_submodule_is_signed()
    {
        // Arrange
        using var repository = await SigningRepository.WithPublishedTopic();
        await repository.Git("-c", "protocol.file.allow=always", "submodule", "--quiet", "add", "-b", "topic", repository.Origin, "module");
        var module = Path.Join(repository.Checkout, "module");
        var original = await repository.Id("HEAD");

        // Act
        var run = await repository.SignHead(apply: true, directory: module);

        // Assert
        run.ShouldSucceedQuietly();
        await repository.Git("-C", module, "verify-commit", "HEAD");
        await repository.ShouldStillBeAt(original);
    }

    [Fact]
    public async Task A_directory_below_the_top_of_the_checkout_is_enough()
    {
        // Arrange
        using var repository = await SigningRepository.WithUnsignedHead();
        var below = Directory.CreateDirectory(Path.Join(repository.Checkout, "first", "second")).FullName;

        // Act
        var run = await repository.SignHead(apply: true, directory: below);

        // Assert
        run.ShouldSucceedQuietly();
        await repository.Git("verify-commit", "HEAD");
    }

    [UnixTheory]
    [UnsupportedOSPlatform("windows")]
    [InlineData("ssh-keygen", "topic checkout/.venv/bin", null)]
    [InlineData("git", "topic checkout/.venv/bin", null)]
    [InlineData("ssh-keygen", "topic checkout/.git/bin", null)]
    [InlineData("ssh-keygen", "topic checkout/.venv/bin", "linked")]
    [InlineData("git", "topic checkout/.venv/bin", "linked")]
    public async Task A_program_in_the_repository_never_starts(string program, string directory, string? link)
    {
        // Arrange
        using var repository = await SigningRepository.WithPublishedTopic();
        var entry = link is null ? null : repository.At(link);
        var marker = repository.PlantProgram(program, repository.At(directory), entry);
        if (entry is not null)
        {
            Directory.CreateSymbolicLink(entry, repository.At(directory));
        }

        // Act
        var run = await repository.SignBranch(apply: true);

        // Assert
        marker.ShouldNotExistAsFile();
        run.ShouldSucceedQuietly();
    }

    [UnixTheory]
    [UnsupportedOSPlatform("windows")]
    [InlineData("ssh-keygen")]
    [InlineData("git")]
    public async Task A_program_of_the_main_checkout_never_starts_in_a_linked_worktree(string program)
    {
        // Arrange
        using var repository = await SigningRepository.WithUnsignedHead();
        var linked = repository.At("linked checkout");
        await repository.Git("worktree", "add", "--quiet", "-b", "linked", linked);
        var marker = repository.PlantProgram(program, Path.Join(repository.Checkout, "bin"));

        // Act
        var run = await repository.SignHead(directory: linked);

        // Assert
        marker.ShouldNotExistAsFile();
        run.ExitCode.ShouldBe(ToolExitCodes.Failed, run.Error);
    }

    [UnixFact]
    [UnsupportedOSPlatform("windows")]
    public async Task A_program_outside_that_is_a_link_into_the_repository_never_starts()
    {
        // Arrange
        using var repository = await SigningRepository.WithUnsignedHead();
        var marker = repository.PlantProgram("planted", repository.Checkout, repository.At("programs"));
        Directory.CreateDirectory(repository.At("programs"));
        File.CreateSymbolicLink(repository.At("programs/ssh-keygen"), Path.Join(repository.Checkout, "planted"));

        // Act
        var run = await repository.SignHead();

        // Assert
        marker.ShouldNotExistAsFile();
        run.ShouldFail(ToolExitCodes.NoResult, "ssh-keygen");
    }

    [UnixFact]
    [UnsupportedOSPlatform("windows")]
    public async Task An_empty_search_path_starts_nothing()
    {
        // Arrange
        using var repository = await SigningRepository.WithUnsignedHead();
        repository.Inherit("PATH", ":.:bin");

        // Act
        var run = await repository.SignHead();

        // Assert
        run.ShouldFail(ToolExitCodes.NoResult, "No absolute PATH directory");
    }

    [UnixFact]
    [UnsupportedOSPlatform("windows")]
    public async Task Relative_and_empty_search_path_entries_are_skipped_and_an_ancestor_of_the_checkout_is_used()
    {
        // Arrange
        using var repository = await SigningRepository.WithUnsignedHead();
        var marker = repository.PlantProgram("ssh-keygen", Path.Join(repository.Checkout, "bin"));
        FakeExecutable.WriteMarker(Path.Join(repository.Checkout, "ssh-keygen"), marker);
        var used = repository.At("ancestor-ran");
        FakeExecutable.WriteScript(repository.At("ssh-keygen"),
            $"""
            : > {FakeExecutable.Quote(used)}
            exec {FakeExecutable.Quote(PathExecutableResolver.Default.Resolve("ssh-keygen"))} "$@"

            """);
        repository.Inherit("PATH", string.Join(
            Path.PathSeparator, "", ".", "bin", repository.Checkout + "/../topic checkout/bin", repository.At(string.Empty), Environment.GetEnvironmentVariable("PATH")));

        // Act
        var run = await repository.SignHead();

        // Assert
        run.ExitCode.ShouldBe(ToolExitCodes.Failed, run.Error);
        marker.ShouldNotExistAsFile();
        used.ShouldExistAsFile();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_git_directory_elsewhere_decides_nothing_for_the_operator(bool shared)
    {
        // Arrange
        using var repository = await SigningRepository.WithPublishedTopic();
        var other = repository.At("other");
        await repository.Git("clone", "--quiet", "--no-local", repository.Checkout, other);
        var checkout = Directory.CreateDirectory(repository.At("pointing")).FullName;
        await File.WriteAllTextAsync(Path.Join(checkout, ".git"), $"gitdir: {(shared ? "own" : Path.Join(other, ".git"))}\n", TestContext.Current.CancellationToken);
        if (shared)
        {
            var own = Directory.CreateDirectory(Path.Join(checkout, "own")).FullName;
            await File.WriteAllTextAsync(Path.Join(own, "commondir"), Path.Join(other, ".git") + "\n", TestContext.Current.CancellationToken);
            await File.WriteAllTextAsync(Path.Join(own, "HEAD"), "ref: refs/heads/topic\n", TestContext.Current.CancellationToken);
        }

        await repository.Git("-C", other, "config", "gpg.ssh.program", repository.At("program"));

        // Act
        var configured = await repository.SignHead(directory: checkout);
        await repository.Git("-C", other, "config", "--unset", "gpg.ssh.program");
        await repository.CreateKey(Path.Join(other, "key"));
        await repository.Configure("user.signingkey", Path.Join(other, "key"));
        var keyed = await repository.SignHead(directory: checkout);

        // Assert
        configured.ShouldFail(ToolExitCodes.NoResult, "gpg.*.program");
        keyed.ShouldFail(ToolExitCodes.NoResult, "user.signingkey names a file inside the repository");
    }

    [UnixFact]
    [UnsupportedOSPlatform("windows")]
    public async Task A_linked_worktree_that_leads_to_another_repository_after_the_check_is_refused()
    {
        // Arrange
        using var repository = await SigningRepository.WithPublishedTopic();
        var linked = repository.At("linked checkout");
        await repository.Git("worktree", "add", "--quiet", "-b", "linked", linked);
        var other = repository.At("other");
        await repository.Git("clone", "--quiet", "--no-local", repository.Checkout, other);
        await repository.Git("-C", other, "branch", "linked");
        var original = await repository.Id("linked");
        var link = await repository.Git("-C", linked, "rev-parse", "--absolute-git-dir");
        repository.RunDuringSignature($"echo {FakeExecutable.Quote(Path.Join(other, ".git"))} > {FakeExecutable.Quote(Path.Join(link, "commondir"))}");

        // Act
        var run = await repository.SignHead(apply: true, directory: linked);

        // Assert
        run.ShouldFail(ToolExitCodes.NoResult, "leads to another repository than the one that was checked");
        var branch = await repository.Id("linked");
        branch.ShouldBe(original);
        var otherBranch = await repository.Git("-C", other, "rev-parse", "linked");
        otherBranch.ShouldBe(original);
    }

    [UnixTheory]
    [UnsupportedOSPlatform("windows")]
    [InlineData("main")]
    [InlineData("worktree")]
    [InlineData("submodule")]
    public async Task Every_call_in_a_checked_repository_names_both_of_its_directories(string layout)
    {
        // Arrange
        using var repository = await SigningRepository.WithPublishedTopic();
        var directory = layout switch
        {
            "worktree" => repository.At("linked checkout"),
            "submodule" => Path.Join(repository.Checkout, "module"),
            _ => repository.Checkout,
        };
        if (layout == "worktree")
        {
            await repository.Git("worktree", "add", "--quiet", "-b", "linked", directory);
        }
        else if (layout == "submodule")
        {
            await repository.Git("-c", "protocol.file.allow=always", "submodule", "--quiet", "add", "-b", "topic", repository.Origin, "module");
        }

        var common = await repository.Git("-C", directory, "rev-parse", "--path-format=absolute", "--git-common-dir");
        var recording = repository.RecordGit();

        // Act
        var run = await repository.SignHead(directory: directory);

        // Assert
        run.ExitCode.ShouldBe(ToolExitCodes.Failed, run.Error);
        var environments = recording.Environments();
        var pinned = environments.Count(static line => line.StartsWith("GIT_DIR=", StringComparison.Ordinal));
        pinned.ShouldBeGreaterThan(0);
        environments.Count(line => line == "GIT_COMMON_DIR=" + common).ShouldBe(pinned);
    }

    [Fact]
    public async Task A_shallow_repository_is_refused()
    {
        // Arrange
        using var repository = await SigningRepository.WithPublishedTopic();
        await File.WriteAllTextAsync(
            Path.Join(repository.Checkout, ".git", "shallow"), await repository.Id("HEAD^") + "\n", TestContext.Current.CancellationToken);

        // Act
        var head = await repository.SignHead();
        var branch = await repository.SignBranch();

        // Assert
        head.ShouldFail(ToolExitCodes.NoResult, "git fetch --unshallow");
        branch.ShouldFail(ToolExitCodes.NoResult, "git fetch --unshallow");
    }

    [UnixTheory]
    [UnsupportedOSPlatform("windows")]
    [InlineData("git version 2.33.8")]
    [InlineData("git version 1.99.0")]
    [InlineData("another program")]
    public async Task An_older_or_unknown_git_is_refused(string version)
    {
        // Arrange
        using var repository = await SigningRepository.WithUnsignedHead();
        repository.ReportVersion(version);

        // Act
        var run = await repository.SignHead();

        // Assert
        run.ShouldFail(ToolExitCodes.NoResult, "Git 2.34 or later");
    }

    [UnixTheory]
    [UnsupportedOSPlatform("windows")]
    [InlineData("git version 2.34.0")]
    [InlineData("git version 2.39.5 (Apple Git-154)")]
    [InlineData("git version 3.0.0-rc1")]
    public async Task A_supported_git_is_used(string version)
    {
        // Arrange
        using var repository = await SigningRepository.WithUnsignedHead();
        repository.ReportVersion(version);

        // Act
        var run = await repository.SignHead();

        // Assert
        run.ExitCode.ShouldBe(ToolExitCodes.Failed, run.Error);
    }
}
