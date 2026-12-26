using System.Runtime.Versioning;
using SharedKernel.Processes;

namespace SharedKernel.Repositories.Tests.Unit;

/// <summary>Tests that a repository cannot choose keys, trust, programs or addresses for the operator.</summary>
public sealed class CommitSignerConfigurationTests
{
    private const string Secret = "secret-marker";

    [Theory]
    [InlineData("gpg.ssh.allowedSignersFile", "gpg.*.allowedsignersfile")]
    [InlineData("gpg.ssh.program", "gpg.*.program")]
    [InlineData("gpg.minTrustLevel", "gpg.mintrustlevel")]
    [InlineData("user.signingkey", "user.signingkey")]
    [InlineData("core.sshCommand", "core.sshcommand")]
    [InlineData("core.gitProxy", "core.gitproxy")]
    [InlineData("core.askPass", "core.askpass")]
    [InlineData("core.alternateRefsCommand", "core.alternaterefscommand")]
    [InlineData("credential.helper", "credential.helper")]
    [InlineData("alias.credential-synthetic", "alias.credential-synthetic")]
    [InlineData("credential.https://user:secret-marker@example.invalid.helper", "credential.*.helper")]
    [InlineData("url.https://user:secret-marker@example.invalid/.insteadOf", "url.*.insteadof")]
    [InlineData("url.ssh://git@example.invalid/.pushInsteadOf", "url.*.pushinsteadof")]
    [InlineData("http.proxy", "http.proxy")]
    [InlineData("filter.media.clean", "filter.*.clean")]
    [InlineData("hook.marker.command", "hook.*.command")]
    [InlineData("protocol.ext.allow", "protocol.*.allow")]
    [InlineData("push.gpgSign", "push.gpgsign")]
    [InlineData("ssh.variant", "ssh.variant")]
    [InlineData("remote.origin.receivepack", "remote.*.receivepack")]
    [InlineData("remote.origin.uploadpack", "remote.*.uploadpack")]
    [InlineData("remote.origin.vcs", "remote.*.vcs")]
    [InlineData("remote.origin.proxy", "remote.*.proxy")]
    [InlineData("remote.origin.promisor", "remote.*.promisor")]
    [InlineData("remote.origin.partialCloneFilter", "remote.*.partialclonefilter")]
    [InlineData("extensions.partialClone", "extensions.partialclone")]
    [InlineData("lfs.extension.marker.clean", "lfs.*.clean")]
    [InlineData("lfs.url", "lfs.url")]
    [InlineData("lfs.pushurl", "lfs.pushurl")]
    [InlineData("lfs.access", "lfs.access")]
    [InlineData("lfs.customtransfer.marker.path", "lfs.*.path")]
    [InlineData("lfs.standalonetransferagent", "lfs.standalonetransferagent")]
    [InlineData("lfs.https://example.invalid/.standalonetransferagent", "lfs.*.standalonetransferagent")]
    [InlineData("include.path", "include.path")]
    [InlineData("includeIf.gitdir:/tmp/.path", "includeif.*.path")]
    public async Task A_setting_of_the_repository_that_decides_for_the_operator_is_refused(string name, string reported)
    {
        // Arrange
        using var repository = await SigningRepository.WithUnsignedHead();
        var original = await repository.Id("HEAD");
        await repository.Git("config", name, Secret);

        // Act
        var run = await repository.SignHead(apply: true);

        // Assert
        run.ShouldFail(ToolExitCodes.NoResult, reported);
        run.Error.ShouldContain("your own Git configuration", StringComparison.Ordinal);
        run.Error.ShouldContain("git config --local --name-only --list", StringComparison.Ordinal);
        run.Error.ShouldContain("--worktree", StringComparison.Ordinal);
        run.Error.ShouldContain("includeIf \"gitdir:", StringComparison.Ordinal);
        run.Error.ShouldNotContain(Secret, StringComparison.Ordinal);
        run.Output.ShouldBe(string.Empty);
    }

    [UnixFact]
    [UnsupportedOSPlatform("windows")]
    public async Task A_refused_repository_gets_no_other_call()
    {
        // Arrange
        using var repository = await SigningRepository.WithPublishedTopic();
        await repository.Git("config", "core.sshCommand", Secret);
        var recording = repository.RecordGit();

        // Act
        var run = await repository.SignBranch();

        // Assert
        run.ShouldFail(ToolExitCodes.NoResult, "core.sshcommand");
        recording.Calls().ShouldHaveSingleItem(static call => !call.EndsWith(" version", StringComparison.Ordinal))
            .ShouldContain(" config --list ", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Settings_that_the_large_file_storage_writes_itself_are_no_obstacle()
    {
        // Arrange
        using var repository = await SigningRepository.WithUnsignedHead();
        await repository.Git("config", "lfs.repositoryformatversion", "0");
        await repository.Git("config", "lfs.https://example.invalid/name.git/info/lfs.access", "basic");

        // Act
        var run = await repository.SignHead();

        // Assert
        run.ExitCode.ShouldBe(ToolExitCodes.Failed, run.Error);
    }

    [Theory]
    [InlineData("configuration")]
    [InlineData(".git/configuration")]
    public async Task A_global_configuration_inside_the_repository_is_refused(string path)
    {
        // Arrange
        using var repository = await SigningRepository.WithUnsignedHead();
        var inside = Path.Join(repository.Checkout, path);
        File.Copy(repository.OperatorConfiguration, inside);
        repository.Inherit("GIT_CONFIG_GLOBAL", inside);

        // Act
        var run = await repository.SignHead();

        // Assert
        run.ShouldFail(ToolExitCodes.NoResult, "Your own Git configuration reads a file inside the repository");
        run.Output.ShouldBe(string.Empty);
    }

    [SymbolicLinkFact]
    public async Task A_global_configuration_that_is_a_link_into_the_repository_is_refused()
    {
        // Arrange
        using var repository = await SigningRepository.WithUnsignedHead();
        var inside = Path.Join(repository.Checkout, "configuration");
        File.Copy(repository.OperatorConfiguration, inside);
        File.CreateSymbolicLink(repository.At("linked-configuration"), inside);
        repository.Inherit("GIT_CONFIG_GLOBAL", repository.At("linked-configuration"));

        // Act
        var run = await repository.SignHead();

        // Assert
        run.ShouldFail(ToolExitCodes.NoResult, "Your own Git configuration reads a file inside the repository");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_file_inside_the_repository_that_the_configuration_of_the_operator_includes_is_refused(bool global)
    {
        // Arrange
        using var repository = await SigningRepository.WithUnsignedHead();
        var inside = Path.Join(repository.Checkout, "included");
        await File.WriteAllTextAsync(inside, "[core]\n\tabbrev = 12\n", TestContext.Current.CancellationToken);
        if (global)
        {
            await repository.Configure("include.path", inside);
        }
        else
        {
            repository.Inherit("GIT_CONFIG_COUNT", "1");
            repository.Inherit("GIT_CONFIG_KEY_0", "include.path");
            repository.Inherit("GIT_CONFIG_VALUE_0", inside);
        }

        // Act
        var run = await repository.SignHead();

        // Assert
        run.ShouldFail(ToolExitCodes.NoResult, "Your own Git configuration reads a file inside the repository");
        run.Error.ShouldContain("included", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_file_outside_that_the_configuration_of_the_operator_includes_is_used()
    {
        // Arrange
        using var repository = await SigningRepository.WithUnsignedHead();
        var outside = repository.At("included");
        await File.WriteAllTextAsync(outside, "[user]\n\tname = Included Operator\n", TestContext.Current.CancellationToken);
        await repository.Configure("include.path", outside);

        // Act
        var run = await repository.SignHead();

        // Assert
        run.ExitCode.ShouldBe(ToolExitCodes.Failed, run.Error);
        run.Output.ShouldContain("\ncommitter: Included Operator <", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_setting_of_a_linked_worktree_is_refused()
    {
        // Arrange
        using var repository = await SigningRepository.WithUnsignedHead();
        await repository.Git("config", "extensions.worktreeConfig", "true");
        await repository.Git("config", "--worktree", "gpg.ssh.program", Secret);

        // Act
        var run = await repository.SignHead();

        // Assert
        run.ShouldFail(ToolExitCodes.NoResult, "gpg.*.program");
    }

    [Fact]
    public async Task Settings_of_the_operator_apply_from_the_global_file_and_the_environment()
    {
        // Arrange
        using var repository = await SigningRepository.WithPublishedTopic();
        await repository.Git("remote", "set-url", "origin", "synthetic:" + Path.GetFileName(repository.Origin));
        await repository.Configure("url." + repository.Address[..(repository.Address.LastIndexOf('/', StringComparison.Ordinal) + 1)] + ".insteadOf", "synthetic:");
        repository.Inherit("GIT_CONFIG_COUNT", "1");
        repository.Inherit("GIT_CONFIG_KEY_0", "user.name");
        repository.Inherit("GIT_CONFIG_VALUE_0", "Operator Of The Environment");

        // Act
        var run = await repository.SignBranch(apply: true);

        // Assert
        run.ShouldSucceedQuietly();
        run.Output.ShouldContain($"\npush address: {repository.Address}\ncommitter: Operator Of The Environment <", StringComparison.Ordinal);
        var tip = await repository.OriginTip();
        var head = await repository.Id("HEAD");
        tip.ShouldBe(head);
    }

    [Theory]
    [InlineData("gpg.ssh.allowedSignersFile", "allowed")]
    [InlineData("gpg.ssh.allowedSignersFile", ".git/allowed")]
    [InlineData("gpg.ssh.revocationFile", "revoked")]
    [InlineData("user.signingkey", "key")]
    [InlineData("user.signingkey", ".git/key")]
    public async Task A_file_of_the_repository_decides_no_trust_and_no_key(string name, string path)
    {
        // Arrange
        using var repository = await SigningRepository.WithUnsignedHead();
        var original = await repository.Id("HEAD");
        await repository.CreateKey(Path.Join(repository.Checkout, "key"));
        await repository.CreateKey(Path.Join(repository.Checkout, ".git", "key"));
        await repository.Configure(name, Path.Join(repository.Checkout, path));

        // Act
        var absolute = await repository.SignHead(apply: true);
        await repository.Configure(name, path);
        var relative = await repository.SignHead(apply: true);

        // Assert
        absolute.ShouldFail(ToolExitCodes.NoResult, name + " names a file inside the repository");
        relative.ShouldFail(ToolExitCodes.NoResult, name + " names a file inside the repository");
        await repository.ShouldStillBeAt(original);
    }

    [SymbolicLinkTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_link_between_the_repository_and_the_trusted_keys_is_followed(bool intoTheRepository)
    {
        // Arrange
        using var repository = await SigningRepository.WithUnsignedHead();
        var inside = Path.Join(repository.Checkout, "allowed");
        var outside = repository.At("linked");
        if (intoTheRepository)
        {
            await File.WriteAllTextAsync(inside, string.Empty, TestContext.Current.CancellationToken);
            File.CreateSymbolicLink(outside, inside);
        }
        else
        {
            File.CreateSymbolicLink(inside, repository.At("allowed"));
            File.CreateSymbolicLink(outside, inside);
        }

        await repository.Configure("gpg.ssh.allowedSignersFile", outside);

        // Act
        var run = await repository.SignHead();

        // Assert
        run.ShouldFail(ToolExitCodes.NoResult, "names a file inside the repository");
    }

    [Fact]
    public async Task A_file_of_the_main_checkout_decides_nothing_in_a_linked_worktree()
    {
        // Arrange
        using var repository = await SigningRepository.WithUnsignedHead();
        var linked = repository.At("linked checkout");
        await repository.Git("worktree", "add", "--quiet", "-b", "linked", linked);
        await repository.Configure("gpg.ssh.allowedSignersFile", Path.Join(repository.Checkout, "allowed"));

        // Act
        var run = await repository.SignHead(directory: linked);

        // Assert
        run.ShouldFail(ToolExitCodes.NoResult, "names a file inside the repository");
    }

    [UnixTheory]
    [UnsupportedOSPlatform("windows")]
    [InlineData("pre-push", false)]
    [InlineData("reference-transaction", false)]
    [InlineData("pre-push", true)]
    [InlineData("reference-transaction", true)]
    public async Task No_hook_file_runs(string name, bool global)
    {
        // Arrange
        using var repository = await SigningRepository.WithPublishedTopic();
        var hooks = global ? repository.At("hooks") : null;
        var marker = repository.AddHook(name, hooks);
        if (hooks is not null)
        {
            repository.Inherit("GIT_CONFIG_COUNT", "1");
            repository.Inherit("GIT_CONFIG_KEY_0", "core.hooksPath");
            repository.Inherit("GIT_CONFIG_VALUE_0", hooks);
        }

        var head = await repository.Id("HEAD");
        File.Delete(marker);

        // Act
        var run = await repository.SignBranch(apply: true);

        // Assert
        run.ShouldSucceedQuietly();
        marker.ShouldNotExistAsFile();
    }

    [UnixFact]
    [UnsupportedOSPlatform("windows")]
    public async Task A_hooks_directory_of_the_repository_is_no_obstacle_and_runs_nothing()
    {
        // Arrange
        using var repository = await SigningRepository.WithPublishedTopic();
        var hooks = repository.At("repository hooks");
        var marker = repository.AddHook("pre-push", hooks);
        await repository.Git("config", "core.hooksPath", hooks);
        var head = await repository.Id("HEAD");
        File.Delete(marker);

        // Act
        var run = await repository.SignBranch(apply: true);

        // Assert
        run.ShouldSucceedQuietly();
        marker.ShouldNotExistAsFile();
    }

    [UnixTheory]
    [UnsupportedOSPlatform("windows")]
    [InlineData(false)]
    [InlineData(true)]
    public async Task No_file_system_monitor_runs(bool global)
    {
        // Arrange
        using var repository = await SigningRepository.WithPublishedTopic();
        var marker = repository.AddHook("monitor", repository.At("programs"));
        await repository.Git("config", global ? "--global" : "--local", "core.fsmonitor", repository.At("programs/monitor"));
        File.Delete(marker);

        // Act
        var signedBranch = await repository.SignBranch(apply: true);
        await repository.Git("-c", "core.fsmonitor=false", "commit", "--quiet", "--allow-empty", "--no-gpg-sign", "-m", "fix: unsigned");
        var signedHead = await repository.SignHead(apply: true);

        // Assert
        signedBranch.ShouldSucceedQuietly();
        signedHead.ShouldSucceedQuietly();
        marker.ShouldNotExistAsFile();
    }

    [Fact]
    public async Task Push_options_of_the_repository_are_not_sent()
    {
        // Arrange
        using var repository = await SigningRepository.WithPublishedTopic();
        await repository.Git("config", "push.pushOption", "merge_request.merge_when_pipeline_succeeds");

        // Act
        var run = await repository.SignBranch(apply: true);

        // Assert
        run.ShouldSucceedQuietly("The remote accepts no push options, so Git would fail if it sent one.");
    }

    [UnixTheory]
    [UnsupportedOSPlatform("windows")]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_filter_that_the_repository_selects_does_not_run(bool apply)
    {
        // Arrange
        using var repository = await SigningRepository.WithPublishedTopic();
        var marker = await repository.SelectFilterForRacyFile();

        // Act
        var branch = await repository.SignBranch(apply);
        var head = await repository.SignHead(apply);

        // Assert
        branch.Error.ShouldBe(string.Empty);
        head.Error.ShouldBe(string.Empty);
        marker.ShouldNotExistAsFile();
    }

    [UnixFact]
    [UnsupportedOSPlatform("windows")]
    public async Task A_missing_commit_is_not_fetched_from_a_remote_of_the_repository()
    {
        // Arrange
        using var repository = await SigningRepository.WithPublishedTopic();
        var marker = repository.AddHook("upload-pack", repository.At("programs"));
        await repository.Git("config", "core.repositoryFormatVersion", "1");
        await repository.Git("config", "extensions.partialClone", "planted");
        await repository.Git("config", "remote.planted.promisor", "true");
        await repository.Git("config", "remote.planted.url", repository.Origin);
        await repository.Git("config", "remote.planted.uploadpack", repository.At("programs/upload-pack"));
        await File.WriteAllTextAsync(
            Path.Join(repository.Checkout, ".git", "refs", "remotes", "origin", "main"), new string('1', 40) + "\n", TestContext.Current.CancellationToken);

        // Act
        var run = await repository.SignBranch();

        // Assert
        run.ExitCode.ShouldBe(ToolExitCodes.NoResult);
        marker.ShouldNotExistAsFile();
    }

    [UnixFact]
    [UnsupportedOSPlatform("windows")]
    public async Task Every_call_has_the_settings_that_the_repository_cannot_change()
    {
        // Arrange
        using var repository = await SigningRepository.WithPublishedTopic();
        var recording = repository.RecordGit();

        // Act
        var run = await repository.SignBranch(apply: true);

        // Assert
        run.ShouldSucceedQuietly();
        foreach (var setting in (string[])["core.hooksPath=/dev/null", "core.fsmonitor=false", "core.commitGraph=false"])
        {
            recording.Calls().ShouldAllSatisfy(call => call.ShouldContain($"-c {setting} ", StringComparison.Ordinal));
        }
    }
}
