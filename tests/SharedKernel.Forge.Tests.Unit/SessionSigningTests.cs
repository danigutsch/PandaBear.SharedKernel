using System.Diagnostics;
using SharedKernel.Processes;

namespace SharedKernel.Forge.Tests.Unit;

/// <summary>Guards that the train signs with the key that its session selects, and takes nothing else from that selection.</summary>
[Trait(TestTraitNames.CapabilityName, "Forge")]
public sealed class SessionSigningTests
{
    [Fact]
    public async Task A_candidate_is_signed_with_the_key_of_the_session_and_not_with_that_of_the_account()
    {
        // Arrange
        using var scenario = await ForgeClone.Create(TestContext.Current.CancellationToken);
        using var keys = new TemporaryDirectory();
        var account = await SigningSession.CreateKey(keys.Path, "account", TestContext.Current.CancellationToken);
        var session = await SigningSession.CreateKey(keys.Path, "session", TestContext.Current.CancellationToken);
        var member = await scenario.Branch(1, "feat/a", "main", "a.txt", "a\n", TestContext.Current.CancellationToken);
        await scenario.Clone.RunGit(["config", "gpg.format", "ssh"], TestContext.Current.CancellationToken);
        await scenario.Clone.RunGit(["config", "commit.gpgsign", "true"], TestContext.Current.CancellationToken);
        await scenario.Clone.RunGit(["config", "user.signingkey", account], TestContext.Current.CancellationToken);
        var signers = Path.Join(keys.Path, "allowed_signers");
        await File.WriteAllTextAsync(signers, "* " + await File.ReadAllTextAsync(session + ".pub", TestContext.Current.CancellationToken), TestContext.Current.CancellationToken);
        await scenario.Clone.RunGit(["config", "gpg.ssh.allowedSignersFile", signers], TestContext.Current.CancellationToken);
        var clone = new GitClone(scenario.Clone.RootPath, PathExecutableResolver.Default, SigningSession.Select(("gpg.format", "ssh"), ("user.signingkey", session)));
        var git = new TrainGit(clone, Rows.Policy, verifySignatures: false);

        // Act
        var build = await git.BuildCandidate("train/candidate-1", [member], allOrNothing: true, TestContext.Current.CancellationToken);

        // Assert
        var state = await scenario.Clone.RunGit(["log", "-1", "--format=%G?", build.Sha], TestContext.Current.CancellationToken);
        state.Trim().ShouldBe("G", "only the key of the session is trusted here, and a hardware key of the account would wait for a touch that never comes");
    }

    [Fact]
    public void Only_the_choice_of_the_key_is_taken_from_the_session()
    {
        // Arrange
        var start = new ProcessStartInfo("git");
        start.Environment.Clear();
        var session = SigningSession.Select(("core.sshCommand", "other"), ("User.SigningKey", "agent"), ("gpg.ssh.program", "other"), ("gpg.format", "ssh"));

        // Act
        SessionSigning.Apply(start, session);

        // Assert
        var variables = start.Environment.OrderBy(static pair => pair.Key, StringComparer.Ordinal).Select(static pair => $"{pair.Key}={pair.Value}").ToArray();
        variables.ShouldBe(
            ["GIT_CONFIG_COUNT=2", "GIT_CONFIG_KEY_0=User.SigningKey", "GIT_CONFIG_KEY_1=gpg.format", "GIT_CONFIG_VALUE_0=agent", "GIT_CONFIG_VALUE_1=ssh"],
            "a program or a transport of the session could redirect a run that holds the token of the forge");
    }

    [Fact]
    public void A_session_without_a_choice_changes_nothing()
    {
        // Arrange
        var start = new ProcessStartInfo("git");
        start.Environment.Clear();

        // Act
        SessionSigning.Apply(start, static _ => null);
        SessionSigning.Apply(start, SigningSession.Select(("core.editor", "true")));

        // Assert
        start.Environment.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("private-detail", "GIT_CONFIG_COUNT is not a number")]
    [InlineData("1", "GIT_CONFIG_COUNT announces GIT_CONFIG_KEY_0, which is not set")]
    public void A_choice_that_cannot_be_read_stops_the_run(string count, string expected)
    {
        // Arrange
        var start = new ProcessStartInfo("git");

        // Act
        var exception = ShouldAssertionExtensions.ShouldThrow<GitCommandException>(
            () => SessionSigning.Apply(start, name => name == "GIT_CONFIG_COUNT" ? count : null));

        // Assert
        exception.Message.ShouldStartWith(expected, StringComparison.Ordinal, "without the choice git would sign with the key of the person who owns the account");
        exception.Message.ShouldNotContain("private-detail", StringComparison.Ordinal);
    }
}
