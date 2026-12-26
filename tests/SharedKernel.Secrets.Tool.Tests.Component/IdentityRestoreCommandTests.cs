using System.Runtime.Versioning;
using System.Text;

namespace SharedKernel.Secrets.Tool.Tests.Component;

/// <summary>Tests <c>identity restore</c> with a fake age-keygen, and once with the real one.</summary>
[Trait(TestTraitNames.CapabilityName, "Secrets")]
[UnsupportedOSPlatform("windows")]
public sealed class IdentityRestoreCommandTests
{
    [UnixFact]
    public async Task Without_force_it_previews_and_reads_and_writes_nothing()
    {
        // Arrange
        using var scenario = IdentityScenario.Empty();

        // Act
        var run = await scenario.Run(Encoding.UTF8.GetBytes(FakeKeys.Secret), "identity", "restore", "--identity", scenario.FilePath);

        // Assert
        run.ShouldSucceed();
        run.Output.ShouldContain($"Preview: would write the identity from standard input to {scenario.FilePath}", StringComparison.Ordinal);
        run.Output.ShouldContain("--force", StringComparison.Ordinal);
        scenario.Runner.Requests.ShouldBeEmpty();
        scenario.ShouldHaveNothingWritten();
    }

    [UnixFact]
    public async Task The_identity_is_written_verbatim_to_a_private_file_in_a_new_private_directory()
    {
        // Arrange
        using var scenario = IdentityScenario.Empty();
        const string note = "# restored\r\n" + FakeKeys.Secret + "\n";

        // Act
        var run = await scenario.Restore(note, "--recipient", TestRecipients.First);

        // Assert
        run.ShouldSucceed();
        run.Output.ShouldContain($"Public recipient: {TestRecipients.First}", StringComparison.Ordinal);
        run.ShouldNotShowAKey();
        var written = await File.ReadAllTextAsync(scenario.FilePath, TestContext.Current.CancellationToken);
        written.ShouldBe(note);
        File.GetUnixFileMode(scenario.FilePath).ShouldBe(IdentityScenario.PrivateFile);
        File.GetUnixFileMode(scenario.DirectoryPath).ShouldBe(IdentityScenario.PrivateDirectory);
        Directory.EnumerateFileSystemEntries(scenario.DirectoryPath).ShouldHaveSingleItem();
        var request = scenario.Runner.Requests.ShouldHaveSingleItem();
        request.Arguments.ShouldBe(["-y"]);
        request.Environment.ShouldBeEmpty();
    }

    [UnixTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task An_existing_identity_is_kept_and_has_its_own_exit_code(bool force)
    {
        // Arrange
        using var scenario = IdentityScenario.WithContent("existing");
        string[] options = force ? ["--force"] : [];

        // Act
        var run = await scenario.Run(Encoding.UTF8.GetBytes(FakeKeys.Secret), ["identity", "restore", "--identity", scenario.FilePath, .. options]);

        // Assert
        run.ShouldFail(3, "already exists; it is never overwritten");
        var kept = await File.ReadAllTextAsync(scenario.FilePath, TestContext.Current.CancellationToken);
        kept.ShouldBe("existing");
        scenario.Runner.Requests.ShouldBeEmpty();
    }

    [UnixFact]
    public async Task The_identity_of_another_recipient_is_not_written()
    {
        // Arrange
        using var scenario = IdentityScenario.Empty();

        // Act
        var run = await scenario.Restore(FakeKeys.Secret, "--recipient", TestRecipients.Second);

        // Assert
        run.ShouldFail(1, $"not the identity of {TestRecipients.Second}");
        run.ShouldNotShowAKey();
        scenario.ShouldHaveNothingWritten();
    }

    [UnixTheory]
    [InlineData("")]
    [InlineData("QQQQ is not an identity\n")]
    [InlineData("# comment only\n")]
    [InlineData("AGE-PLUGIN-YUBIKEY-1QQQQQQQQQQQ\n")]
    [InlineData("AGE-SECRET-KEY-1QQQQTRUNCATED\n")]
    [InlineData(FakeKeys.Secret + "\n" + FakeKeys.Varied + "\n")]
    public async Task Input_that_is_not_one_identity_is_refused_and_not_shown(string input)
    {
        // Arrange
        using var scenario = IdentityScenario.Empty();

        // Act
        var run = await scenario.Restore(input);

        // Assert
        run.ExitCode.ShouldBe(2);
        run.Error.ShouldNotBeEmpty();
        run.ShouldNotShowAKey();
        scenario.ShouldHaveNothingWritten();
    }

    [RealAgeFact]
    public async Task A_real_identity_is_restored_and_recognised()
    {
        // Arrange
        using var scenario = IdentityScenario.Empty();
        var runner = new SystemToolRunner();
        var original = Path.Join(scenario.Home, "original");
        var keygen = await SecretsToolHarness.Run(scenario.Home, runner, RealPrograms.Find, null, null, "keygen", "--output", original, "--force");
        var identity = await File.ReadAllBytesAsync(original, TestContext.Current.CancellationToken);
        var recipient = keygen.Output.Split('\n')[0].Split(' ')[^1];

        // Act
        var restored = await SecretsToolHarness.Run(scenario.Home, runner, RealPrograms.Find, identity, null, "identity", "restore", "--identity", scenario.FilePath, "--recipient", recipient, "--force");
        var check = await SecretsToolHarness.Run(scenario.Home, runner, RealPrograms.Find, null, null, "identity", "check", "--identity", scenario.FilePath, "--recipient", recipient);

        // Assert
        restored.ShouldSucceed();
        restored.ShouldNotShowAKey();
        check.ShouldSucceed();
        check.ShouldNotShowAKey();
        var written = await File.ReadAllBytesAsync(scenario.FilePath, TestContext.Current.CancellationToken);
        written.ShouldBe(identity);
    }
}
