using System.Runtime.Versioning;
using SharedKernel.Processes;

namespace SharedKernel.Repositories.Tests.Unit;

/// <summary>Tests creating the signing key of an agent in a private directory.</summary>
[UnsupportedOSPlatform("windows")]
public sealed class SigningKeyProvisionerTests
{
    private const UnixFileMode OwnerOnly = UnixFileMode.UserRead | UnixFileMode.UserWrite;

    [UnixFact]
    public async Task A_new_key_belongs_to_its_owner_only_and_is_reported_by_its_public_half()
    {
        // Arrange
        using var directory = new SigningKeyDirectory();
        var key = directory.At("keys/agent");

        // Act
        var run = await SigningKeyDirectory.Create(key, "agent@example.invalid");

        // Assert
        run.ShouldSucceedQuietly();
        File.GetUnixFileMode(key).ShouldBe(OwnerOnly);
        File.GetUnixFileMode(Path.GetDirectoryName(key)!).ShouldBe(OwnerOnly | UnixFileMode.UserExecute);
        var publicKey = await SigningKeyDirectory.Read(key + ".pub");
        publicKey.ShouldContain("ssh-ed25519 ", StringComparison.Ordinal);
        publicKey.ShouldEndWith(" agent@example.invalid\n", StringComparison.Ordinal);
        run.Output.ShouldContain(publicKey.Trim(), StringComparison.Ordinal);
        run.Output.ShouldNotContain("PRIVATE KEY", StringComparison.Ordinal);
        SigningKeyDirectory.Names(key).ShouldBe(["agent", "agent.pub"], "No staging directory is left.");
    }

    [UnixFact]
    public async Task An_existing_key_is_never_replaced()
    {
        // Arrange
        using var directory = new SigningKeyDirectory();
        var key = directory.At("agent");
        await SigningKeyDirectory.Create(key);
        var original = await SigningKeyDirectory.Read(key);

        // Act
        var run = await SigningKeyDirectory.Create(key, "another-comment");

        // Assert
        run.ShouldSucceedQuietly();
        var current = await SigningKeyDirectory.Read(key);
        current.ShouldBe(original);
    }

    [UnixFact]
    public async Task Concurrent_runs_agree_on_one_key()
    {
        // Arrange
        using var directory = new SigningKeyDirectory();
        var key = directory.At("agent");

        // Act
        var runs = await Task.WhenAll(Enumerable.Range(0, 8).Select(async _ => await SigningKeyDirectory.Create(key)));

        // Assert
        runs.ShouldAllSatisfy(static run => run.ShouldSucceedQuietly());
        runs.Select(static run => run.Output.Split('\n')[^3]).Distinct(StringComparer.Ordinal).ShouldHaveSingleItem();
        SigningKeyDirectory.Names(key).ShouldBe(["agent", "agent.pub"]);
    }

    [UnixFact]
    public async Task A_lost_private_key_is_replaced_and_its_public_half_is_kept()
    {
        // Arrange
        using var directory = new SigningKeyDirectory();
        var key = directory.At("agent");
        await SigningKeyDirectory.Create(key);
        var original = await SigningKeyDirectory.Read(key + ".pub");
        File.Delete(key);

        // Act
        var run = await SigningKeyDirectory.Create(key);

        // Assert
        run.ShouldSucceedQuietly();
        var replacement = await SigningKeyDirectory.Read(key + ".pub");
        replacement.ShouldNotBe(original);
        var retained = Directory.GetFiles(directory.Root, "agent.pub.previous-*").ShouldHaveSingleItem();
        var retainedText = await SigningKeyDirectory.Read(retained);
        retainedText.ShouldBe(original);
        run.Output.ShouldContain(retained, StringComparison.Ordinal);
    }

    [UnixFact]
    public async Task A_public_half_of_another_key_is_refused_and_kept()
    {
        // Arrange
        using var directory = new SigningKeyDirectory();
        var key = directory.At("agent");
        var other = directory.At("other");
        await SigningKeyDirectory.Create(key);
        await SigningKeyDirectory.Create(other);
        File.Copy(other + ".pub", key + ".pub", overwrite: true);

        // Act
        var run = await SigningKeyDirectory.Create(key);

        // Assert
        run.ShouldFail(ToolExitCodes.NoResult, "does not match");
        var publicKey = await SigningKeyDirectory.Read(key + ".pub");
        var otherKey = await SigningKeyDirectory.Read(other + ".pub");
        publicKey.ShouldBe(otherKey);
    }

    [UnixFact]
    public async Task A_key_that_others_can_read_is_refused_and_not_changed()
    {
        // Arrange
        using var directory = new SigningKeyDirectory();
        var key = directory.At("agent");
        await SigningKeyDirectory.Create(key);
        File.SetUnixFileMode(key, OwnerOnly | UnixFileMode.GroupRead);

        // Act
        var run = await SigningKeyDirectory.Create(key);

        // Assert
        run.ShouldFail(ToolExitCodes.NoResult, "only its owner");
        File.GetUnixFileMode(key).ShouldBe(OwnerOnly | UnixFileMode.GroupRead);
    }

    [UnixFact]
    public async Task A_file_that_is_no_key_is_refused_without_its_content()
    {
        // Arrange
        using var directory = new SigningKeyDirectory();
        var key = directory.At("agent");
        await File.WriteAllTextAsync(key, "secret-marker\n", TestContext.Current.CancellationToken);
        File.SetUnixFileMode(key, OwnerOnly);

        // Act
        var run = await SigningKeyDirectory.Create(key);

        // Assert
        run.ShouldFail(ToolExitCodes.NoResult, "ssh-keygen");
        run.Error.ShouldNotContain("secret-marker", StringComparison.Ordinal);
        SigningKeyDirectory.Names(key).ShouldBe(["agent"]);
    }

    [UnixTheory]
    [InlineData("relative/agent", "comment")]
    [InlineData("/nonexistent/agent", "")]
    [InlineData("/nonexistent/agent", "-comment")]
    [InlineData("/nonexistent/agent", "first\nsecond")]
    public async Task A_relative_path_or_an_unsafe_comment_is_refused(string path, string comment)
    {
        // Act
        var run = await SigningKeyDirectory.Create(path, comment);

        // Assert
        run.ExitCode.ShouldBe(ToolExitCodes.NoResult);
        run.Error.ShouldNotBe(string.Empty);
        Directory.Exists("/nonexistent").ShouldBeFalse();
    }

    [UnixFact]
    public async Task A_run_says_that_the_key_has_no_passphrase()
    {
        // Arrange
        using var directory = new SigningKeyDirectory();

        // Act
        var run = await SigningKeyDirectory.Create(directory.At("agent"));

        // Assert
        run.Output.ShouldContain("The key has no passphrase: whoever can read the file can sign with it.\n", StringComparison.Ordinal);
    }

    [UnixTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_link_is_no_private_key(bool targetExists)
    {
        // Arrange
        using var directory = new SigningKeyDirectory();
        var target = directory.At("target");
        if (targetExists)
        {
            await SigningKeyDirectory.Create(target);
        }

        var key = directory.At("agent");
        File.CreateSymbolicLink(key, target);

        // Act
        var run = await SigningKeyDirectory.Create(key);

        // Assert
        run.ShouldFail(ToolExitCodes.NoResult, "regular file");
        run.Output.ShouldBe(string.Empty);
        File.Exists(target).ShouldBe(targetExists);
    }

    [LinuxFact]
    public async Task A_named_pipe_is_no_private_key()
    {
        // Arrange
        using var directory = new SigningKeyDirectory();
        var key = directory.At("agent");
        var created = await TestProcess.Run(
            PathExecutableResolver.Default.Resolve("mkfifo"), directory.Root, ["-m", "600", key], TestContext.Current.CancellationToken);
        created.ExitCode.ShouldBe(0, created.StandardError);

        // Act
        var run = await SigningKeyDirectory.Create(key);

        // Assert
        run.ShouldFail(ToolExitCodes.NoResult, "regular file");
    }

    [UnixTheory]
    [InlineData(UnixFileMode.GroupWrite, false)]
    [InlineData(UnixFileMode.OtherWrite, false)]
    [InlineData(UnixFileMode.GroupWrite, true)]
    public async Task A_directory_that_others_can_write_holds_no_key(UnixFileMode extra, bool keyExists)
    {
        // Arrange
        using var directory = new SigningKeyDirectory();
        var key = directory.At("agent");
        if (keyExists)
        {
            await SigningKeyDirectory.Create(key);
        }

        File.SetUnixFileMode(directory.Root, OwnerOnly | UnixFileMode.UserExecute | extra);

        // Act
        var run = await SigningKeyDirectory.Create(key);

        // Assert
        run.ShouldFail(ToolExitCodes.NoResult, "group or others can write to the directory");
        File.Exists(key).ShouldBe(keyExists);
    }

    [UnixFact]
    public async Task A_directory_of_another_user_holds_no_key()
    {
        // Arrange
        using var directory = new SigningKeyDirectory();
        var key = directory.At("agent");

        // Act
        var run = await SigningKeyDirectory.Create(key, ownsDirectory: static _ => false);

        // Assert
        run.ShouldFail(ToolExitCodes.NoResult, "does not belong to you");
        Directory.GetFileSystemEntries(directory.Root).ShouldBeEmpty();
    }

    [LinuxFact]
    public async Task The_check_of_the_directory_changes_nothing()
    {
        // Arrange
        using var directory = new SigningKeyDirectory();
        var key = directory.At("agent");
        await SigningKeyDirectory.Create(key);
        var before = await directory.ChangeTime();

        // Act
        var run = await SigningKeyDirectory.Create(key);

        // Assert
        run.ShouldSucceedQuietly();
        var after = await directory.ChangeTime();
        after.ShouldBe(before);
    }

    [UnixFact]
    public async Task A_link_to_a_directory_of_the_user_holds_a_key()
    {
        // Arrange
        using var directory = new SigningKeyDirectory();
        Directory.CreateDirectory(directory.At("keys"), OwnerOnly | UnixFileMode.UserExecute);
        Directory.CreateSymbolicLink(directory.At("linked"), directory.At("keys"));

        // Act
        var run = await SigningKeyDirectory.Create(directory.At("linked/agent"));

        // Assert
        run.ShouldSucceedQuietly();
        directory.At("keys/agent").ShouldExistAsFile();
    }

    [UnixTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_program_of_the_checkout_around_the_key_never_starts(bool linked)
    {
        // Arrange
        using var directory = new SigningKeyDirectory();
        var checkout = Directory.CreateDirectory(directory.At("checkout")).FullName;
        if (linked)
        {
            Directory.CreateDirectory(directory.At("main/.git/worktrees/checkout"));
            await File.WriteAllTextAsync(Path.Join(checkout, ".git"), $"gitdir: {directory.At("main/.git/worktrees/checkout")}\n", TestContext.Current.CancellationToken);
        }
        else
        {
            Directory.CreateDirectory(Path.Join(checkout, ".git"));
        }

        var marker = directory.At("planted-ran");
        var programs = Path.Join(linked ? directory.At("main") : checkout, ".venv", "bin");
        FakeExecutable.WriteMarker(Path.Join(programs, "ssh-keygen"), marker);

        // Act
        var run = await SigningKeyDirectory.Create(
            Path.Join(checkout, "keys", "agent"), searchPath: programs + Path.PathSeparator + Environment.GetEnvironmentVariable("PATH"));

        // Assert
        marker.ShouldNotExistAsFile();
        run.ShouldSucceedQuietly();
    }

    [UnixFact]
    public async Task A_program_beside_a_key_without_a_checkout_is_used()
    {
        // Arrange
        using var directory = new SigningKeyDirectory();
        var marker = directory.At("ran");
        FakeExecutable.WriteMarker(directory.At("ssh-keygen"), marker);

        // Act
        await SigningKeyDirectory.Create(directory.At("agent"), searchPath: directory.Root);

        // Assert
        marker.ShouldExistAsFile("Only a checkout is not trusted.");
    }

    [AccessDenialFact]
    public async Task A_directory_that_its_owner_cannot_read_holds_a_key()
    {
        // Arrange
        using var directory = new SigningKeyDirectory();
        var keys = Directory.CreateDirectory(directory.At("keys"), UnixFileMode.UserWrite | UnixFileMode.UserExecute).FullName;

        // Act
        var created = await SigningKeyDirectory.Create(Path.Join(keys, "agent"));
        var repeated = await SigningKeyDirectory.Create(Path.Join(keys, "agent"));

        // Assert
        File.SetUnixFileMode(keys, OwnerOnly | UnixFileMode.UserExecute);
        created.ShouldSucceedQuietly();
        repeated.ShouldSucceedQuietly();
    }

    [UnixTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_system_that_cannot_tell_the_owner_is_refused(bool isOldLibrary)
    {
        // Arrange
        using var directory = new SigningKeyDirectory();
        Func<string, bool> ownsDirectory = isOldLibrary
            ? static _ => throw new EntryPointNotFoundException("statx is missing")
            : static _ => throw new PlatformNotSupportedException("statx is missing");

        // Act
        var run = await SigningKeyDirectory.Create(directory.At("agent"), ownsDirectory: ownsDirectory);

        // Assert
        run.ShouldFail(ToolExitCodes.NoResult, "statx is missing");
        directory.At("agent").ShouldNotExistAsFile();
    }
}
