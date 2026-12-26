using System.Runtime.Versioning;
using static SharedKernel.Secrets.Tool.Tests.Component.SecretsToolHarness;

namespace SharedKernel.Secrets.Tool.Tests.Component;

/// <summary>Tests <c>identity check</c> with a fake age-keygen.</summary>
[Trait(TestTraitNames.CapabilityName, "Secrets")]
[UnsupportedOSPlatform("windows")]
public sealed class IdentityCheckCommandTests
{
    [UnixFact]
    public async Task A_private_file_in_a_private_directory_passes_without_a_program()
    {
        // Arrange
        using var scenario = IdentityScenario.WithIdentity();

        // Act
        var run = await scenario.Check();

        // Assert
        run.ShouldSucceed();
        run.Output.ShouldContain($"{scenario.FilePath}: private identity file", StringComparison.Ordinal);
        run.ShouldNotShowAKey();
        scenario.Runner.Requests.ShouldBeEmpty();
    }

    [UnixFact]
    public async Task A_missing_file_is_a_finding()
    {
        // Arrange
        using var scenario = IdentityScenario.Empty();

        // Act
        var run = await scenario.Check("--recipient", TestRecipients.First);

        // Assert
        run.ShouldHaveFinding("does not exist");
        scenario.Runner.Requests.ShouldBeEmpty();
    }

    [UnixTheory]
    [InlineData(UnixFileMode.GroupRead, "0640")]
    [InlineData(UnixFileMode.OtherRead, "0604")]
    public async Task A_file_that_others_can_use_is_a_finding(UnixFileMode extra, string mode)
    {
        // Arrange
        using var scenario = IdentityScenario.WithIdentity();
        File.SetUnixFileMode(scenario.FilePath, IdentityScenario.PrivateFile | extra);

        // Act
        var run = await scenario.Check();

        // Assert
        run.ShouldHaveFinding($"{scenario.FilePath}: mode {mode} lets others use it");
    }

    [UnixFact]
    public async Task A_directory_that_others_can_enter_is_a_finding()
    {
        // Arrange
        using var scenario = IdentityScenario.WithIdentity();
        File.SetUnixFileMode(scenario.DirectoryPath, IdentityScenario.PrivateDirectory | UnixFileMode.GroupExecute);

        // Act
        var run = await scenario.Check();

        // Assert
        run.ShouldHaveFinding($"{scenario.DirectoryPath}: mode 0710 lets others use it");
    }

    [UnixFact]
    public async Task A_second_name_of_the_file_is_a_finding()
    {
        // Arrange
        using var scenario = IdentityScenario.WithIdentity();
        File.CreateHardLink(Path.Join(scenario.Home, "copy"), scenario.FilePath);

        // Act
        var run = await scenario.Check();

        // Assert
        run.ShouldHaveFinding("has 2 names (hard links)");
    }

    [UnixTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_link_in_place_of_the_file_or_its_directory_is_a_finding_and_is_not_read(bool directory)
    {
        // Arrange
        using var scenario = IdentityScenario.WithIdentity();
        var target = Path.Join(scenario.Home, "target");
        var link = directory ? scenario.DirectoryPath : scenario.FilePath;
        Directory.Move(link, target);
        File.CreateSymbolicLink(link, target);

        // Act
        var run = await scenario.Check("--recipient", TestRecipients.First);

        // Assert
        run.ShouldHaveFinding($"{link}: is a symbolic link");
        scenario.Runner.Requests.ShouldBeEmpty();
    }

    [Fact(SkipType = typeof(RealPrograms), SkipUnless = nameof(RealPrograms.FifoAvailable), Skip = RealPrograms.FifoUnavailableReason)]
    public async Task A_named_pipe_is_a_finding_and_is_not_waited_for()
    {
        // Arrange
        using var scenario = IdentityScenario.WithDirectory();
        using var made = await new SystemToolRunner().Run(new ToolRequest("/usr/bin/mkfifo", ["-m", "600", scenario.FilePath]), TestContext.Current.CancellationToken);

        // Act
        var run = await scenario.Check("--recipient", TestRecipients.First).WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

        // Assert
        run.ShouldHaveFinding("is not a regular file");
    }

    [UnixFact]
    public async Task The_identity_of_a_given_recipient_is_recognised_and_travels_only_on_standard_input()
    {
        // Arrange
        using var scenario = IdentityScenario.WithIdentity();

        // Act
        var run = await scenario.Check("--recipient", TestRecipients.First);

        // Assert
        run.ShouldSucceed();
        run.Output.ShouldContain($"holds the identity of {TestRecipients.First}", StringComparison.Ordinal);
        run.ShouldNotShowAKey();
        var request = scenario.Runner.Requests.ShouldHaveSingleItem();
        request.Arguments.ShouldBe(["-y"]);
        request.Environment.ShouldBeEmpty();
    }

    [UnixFact]
    public async Task The_identity_of_another_recipient_is_a_finding()
    {
        // Arrange
        using var scenario = IdentityScenario.WithIdentity();

        // Act
        var run = await scenario.Check("--recipient", TestRecipients.Second);

        // Assert
        run.ShouldHaveFinding($"does not hold the identity of {TestRecipients.Second}");
    }

    [UnixFact]
    public async Task A_file_with_two_identities_holds_both_and_not_a_third()
    {
        // Arrange
        using var scenario = IdentityScenario.WithContent($"# laptop\r\n{FakeKeys.Secret}\r\n\r\n{FakeKeys.Varied}");

        // Act
        var both = await scenario.Check("--recipient", TestRecipients.First, "--recipient", TestRecipients.Second);
        var third = await scenario.Check("--recipient", TestRecipients.First, "--recipient", TestRecipients.Third);

        // Assert
        both.ShouldSucceed();
        third.ShouldHaveFinding($"does not hold the identity of {TestRecipients.Third}");
    }

    [UnixTheory]
    [InlineData("AGE-PLUGIN-YUBIKEY-1QQQQQQQQQQQ\n", "not a native age identity")]
    [InlineData("AGE-SECRET-KEY-1TRUNCATED\n", "Could not derive")]
    public async Task Content_that_cannot_be_judged_is_no_verdict_and_not_shown(string content, string problem)
    {
        // Arrange
        using var scenario = IdentityScenario.WithContent(content);

        // Act
        var run = await scenario.Check("--recipient", TestRecipients.First);

        // Assert
        run.ShouldFail(2, problem);
        run.ShouldNotShowAKey();
        run.Error.ShouldNotContain("TRUNCATED", StringComparison.Ordinal);
    }

    [UnixFact]
    public async Task A_file_that_is_too_large_is_not_read()
    {
        // Arrange
        using var scenario = IdentityScenario.WithContent(new string('#', 16 * 1024) + "\n" + FakeKeys.Secret);

        // Act
        var run = await scenario.Check("--recipient", TestRecipients.First);

        // Assert
        run.ShouldFail(2, "16 KiB");
        scenario.Runner.Requests.ShouldBeEmpty();
    }

    [UnixFact]
    public async Task A_missing_program_a_missing_path_and_a_private_key_as_recipient_are_refused()
    {
        // Arrange
        using var scenario = IdentityScenario.WithIdentity();

        // Act
        var noProgram = await Run(scenario.Home, scenario.Runner, ResolveNone, null, null, "identity", "check", "--identity", scenario.FilePath, "--recipient", TestRecipients.First);
        var noPath = await scenario.Run(null, "identity", "check");
        var key = await scenario.Check("--recipient", FakeKeys.Secret);

        // Assert
        noProgram.ShouldFail(2, "was not found on PATH");
        noPath.ShouldFail(2, "No identity file");
        key.ShouldFail(2, "private age identity");
        key.ShouldNotShowAKey();
    }

    [UnixFact]
    public async Task A_file_where_the_directory_should_be_is_a_finding()
    {
        // Arrange
        using var scenario = IdentityScenario.WithIdentity();

        // Act
        var run = await scenario.Run(null, "identity", "check", "--identity", Path.Join(scenario.FilePath, "identity.txt"));

        // Assert
        run.ShouldHaveFinding($"{scenario.FilePath}: is not a directory");
    }

    [UnprivilegedUnixFact]
    public async Task A_directory_of_another_user_is_a_finding()
    {
        // Arrange
        using var scenario = IdentityScenario.Empty();

        // Act
        var run = await scenario.Run(null, "identity", "check", "--identity", "/identity.txt");

        // Assert
        run.ShouldHaveFinding("/: belongs to another user");
    }

    [UnprivilegedUnixFact]
    public async Task A_path_through_a_closed_directory_is_no_verdict()
    {
        // Arrange
        using var scenario = IdentityScenario.WithIdentity();
        var nested = Path.Join(scenario.DirectoryPath, "nested", "identity.txt");
        File.SetUnixFileMode(scenario.DirectoryPath, UnixFileMode.None);

        // Act
        var run = await scenario.Run(null, "identity", "check", "--identity", nested);
        File.SetUnixFileMode(scenario.DirectoryPath, IdentityScenario.PrivateDirectory);

        // Assert
        run.ShouldFail(2, "could not be read");
    }

    [UnixFact]
    public async Task A_file_that_others_can_use_since_the_first_check_is_not_read()
    {
        // Arrange
        using var scenario = IdentityScenario.WithIdentity();

        // Act
        var run = await Run(scenario.Home, scenario.Runner, scenario.ResolveAndOpenFileToOthers, null, null, "identity", "check", "--identity", scenario.FilePath, "--recipient", TestRecipients.First);

        // Assert
        run.ShouldFail(2, "mode 0640 lets others use it");
        run.ShouldNotShowAKey();
        scenario.Runner.Requests.ShouldBeEmpty();
    }

    [UnixFact]
    public async Task A_key_in_place_of_the_path_is_refused_and_not_shown()
    {
        // Arrange
        using var scenario = IdentityScenario.Empty();
        Dictionary<string, string> variables = new() { ["SOPS_AGE_KEY_FILE"] = FakeKeys.Secret };

        // Act
        var run = await Run(scenario.Home, scenario.Runner, ResolveAll, null, variables, "identity", "check");

        // Assert
        run.ShouldFail(2, "never the key itself");
        run.ShouldNotShowAKey();
    }

    [UnixFact]
    public async Task The_path_comes_from_the_environment_when_no_option_names_it()
    {
        // Arrange
        using var scenario = IdentityScenario.WithIdentity();
        Dictionary<string, string> variables = new() { ["SOPS_AGE_KEY_FILE"] = scenario.FilePath };

        // Act
        var run = await Run(scenario.Home, scenario.Runner, ResolveAll, null, variables, "identity", "check");

        // Assert
        run.ShouldSucceed();
    }
}
