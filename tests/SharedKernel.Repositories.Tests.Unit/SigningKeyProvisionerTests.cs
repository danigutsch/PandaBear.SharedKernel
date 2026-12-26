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
        runs.Select(static run => run.Output.Split('\n')[^2]).Distinct(StringComparer.Ordinal).ShouldHaveSingleItem();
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
}
