namespace SharedKernel.Workstation.Tool.Tests.Component;

/// <summary>Tests the <c>workstation tailscale sign-in</c> command.</summary>
[Trait(TestTraitNames.CapabilityName, "WorkstationCommands")]
public sealed class TailscaleSignInCommandTests
{
    [Fact]
    public async Task An_apply_on_windows_opens_the_browser_and_needs_no_configuration()
    {
        // Arrange
        TailnetHost host = new();
        using WorkstationHarness harness = new(string.Empty, host.Answer) { IsWindows = true };
        File.Delete(Path.Join(harness.Root, WorkstationConfiguration.RelativePath));

        // Act
        var run = await harness.Run("tailscale", "sign-in", "apply");

        // Assert
        run.ExitCode.ShouldBe(0, run.Error);
        harness.Commands.Count(static command => command.Contains(" up --login-server=", StringComparison.Ordinal)).ShouldBe(1);
    }

    [Theory]
    [InlineData(true, true, "The sign-in opens your browser. Run it without administrator rights.")]
    [InlineData(false, false, "The sign-in changes the host as root. Add --allow-elevation to allow sudo.")]
    public async Task An_apply_with_the_wrong_rights_exits_2(bool isWindows, bool isElevated, string message)
    {
        // Arrange
        using WorkstationHarness harness = new(string.Empty) { IsWindows = isWindows, IsElevated = isElevated };

        // Act
        var run = await harness.Run("tailscale", "sign-in", "apply");

        // Assert
        run.ShouldFail(ToolExitCodes.NoResult, message);
        harness.Commands.ShouldBeEmpty();
    }

    [Fact]
    public async Task An_apply_on_linux_signs_in_as_root_and_forgets_the_credentials()
    {
        // Arrange
        TailnetHost host = new();
        using WorkstationHarness harness = new(string.Empty, host.Answer);

        // Act
        var run = await harness.Run("tailscale", "sign-in", "apply", "--allow-elevation");

        // Assert
        run.ExitCode.ShouldBe(0, run.Error);
        harness.Started.Count(static command => command.StartsWith("/usr/bin/sudo -- ", StringComparison.Ordinal)).ShouldBe(1);
        harness.Commands.ShouldContain("/usr/bin/sudo -k");
    }
}
