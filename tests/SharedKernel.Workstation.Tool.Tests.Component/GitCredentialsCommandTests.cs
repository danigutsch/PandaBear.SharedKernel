using System.Runtime.Versioning;

namespace SharedKernel.Workstation.Tool.Tests.Component;

/// <summary>Tests that <c>git-credentials</c> gives a value of the document on standard input to Git, and never prints it.</summary>
[Trait(TestTraitNames.CapabilityName, "WorkstationCommands")]
public sealed class GitCredentialsCommandTests
{
    private const string Section = """ "gitCredentials": { "receipt": "receipt", "credentials": [{ "address": "https://forge.example.invalid", "userName": "someone", "member": "service.token" }] } """;
    private const string Document = """{ "service": { "token": "synthetic-secret" } }""";

    [LinuxFact]
    public async Task A_delivery_is_planned_applied_and_known_afterwards()
    {
        // Arrange
        using var harness = WorkstationHarness.WithCredentialStore(Section, "kept");
        harness.Input = Document;

        // Act
        var before = await harness.Run("git-credentials", "status", "--revision", "one");
        var plan = await harness.Run("git-credentials", "plan", "--revision", "one");
        var apply = await harness.Run("git-credentials", "apply", "--revision", "one");
        harness.Input = null;
        var after = await harness.Run("git-credentials", "status", "--revision", "one");
        var other = await harness.Run("git-credentials", "status", "--revision", "two");

        // Assert
        (before.ExitCode, before.Output).ShouldBe((ToolExitCodes.Failed, "git-credentials: not delivered\n"));
        (plan.ExitCode, plan.Output).ShouldBe((ToolExitCodes.Failed, "git-credentials: would store the credential of someone for https://forge.example.invalid\ngit-credentials: would record the delivery in receipt\n"));
        apply.ShouldSucceed();
        apply.Output.ShouldBe("git-credentials: store the credential of someone for https://forge.example.invalid\ngit-credentials: record the delivery in receipt\n");
        var kept = await File.ReadAllTextAsync(Path.Join(harness.Root, "kept"), TestContext.Current.CancellationToken);
        kept.ShouldBe("https://someone:synthetic-secret@forge.example.invalid\n");
        (after.ExitCode, after.Output).ShouldBe((ToolExitCodes.Success, "git-credentials: delivered\n"));
        other.ExitCode.ShouldBe(ToolExitCodes.Failed);
    }

    [LinuxTheory]
    [InlineData("plan")]
    [InlineData("apply")]
    [InlineData("status")]
    [SupportedOSPlatform("linux")]
    public async Task A_configuration_that_another_account_can_change_never_gets_a_secret(string command)
    {
        // Arrange
        using var harness = WorkstationHarness.WithCredentialStore(Section, "kept");
        harness.Input = Document;
        File.SetUnixFileMode(
            Path.Join(harness.Root, ".config/sharedkernel-workstation.json"),
            UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.OtherWrite);

        // Act
        var run = await harness.Run("git-credentials", command, "--revision", "one");

        // Assert
        run.ExitCode.ShouldBe(ToolExitCodes.NoResult);
        run.Error.ShouldContain("decides which programs run, what an elevated command does, or where a secret goes", StringComparison.Ordinal);
        File.Exists(Path.Join(harness.Root, "kept")).ShouldBeFalse();
    }

    [LinuxFact]
    public async Task An_address_without_a_credential_helper_exits_2_and_shows_no_value()
    {
        // Arrange
        using WorkstationHarness harness = new(Section) { Input = Document };
        harness.Write(".gitconfig", "[credential]\n\thelper =\n");

        // Act
        var run = await harness.Run("git-credentials", "apply", "--revision", "one");

        // Assert
        run.ExitCode.ShouldBe(ToolExitCodes.NoResult);
        run.Error.ShouldContain("Git has no credential helper for https://forge.example.invalid, so it would keep nothing.", StringComparison.Ordinal);
        run.Error.ShouldNotContain("synthetic-secret", StringComparison.Ordinal);
    }

    [LinuxTheory]
    [InlineData("plan")]
    [InlineData("status")]
    public async Task Another_operating_system_exits_2(string command)
    {
        // Arrange
        using WorkstationHarness harness = new(Section) { Input = Document, IsWindows = true };

        // Act
        var run = await harness.Run("git-credentials", command, "--revision", "one");

        // Assert
        run.ShouldFail(ToolExitCodes.NoResult, "This command needs Linux.");
    }

    [LinuxFact]
    public async Task A_missing_section_exits_2()
    {
        // Arrange
        using WorkstationHarness harness = new(string.Empty) { Input = Document };

        // Act
        var run = await harness.Run("git-credentials", "plan");

        // Assert
        run.ShouldFail(ToolExitCodes.NoResult, ".config/sharedkernel-workstation.json has no gitCredentials section, which this command needs.");
    }
}
