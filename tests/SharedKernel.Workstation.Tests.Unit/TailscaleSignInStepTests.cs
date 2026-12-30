namespace SharedKernel.Workstation.Tests.Unit;

/// <summary>Tests how <see cref="TailscaleSignInStep"/> signs a host in to its tailnet.</summary>
[Trait(TestTraitNames.CapabilityName, "Tailscale")]
public sealed class TailscaleSignInStepTests
{
    [Theory]
    [InlineData(true, true, "up --login-server=https://control.example.invalid --unattended=true")]
    [InlineData(true, false, "up --login-server=https://control.example.invalid --unattended=false")]
    [InlineData(false, false, "up --login-server=https://control.example.invalid")]
    public async Task An_apply_keeps_the_preferences_and_shows_the_address(bool isWindows, bool staysConnected, string arguments)
    {
        // Arrange
        TailscaleSignInScenario host = new();
        if (!staysConnected)
        {
            host.Preferences = """{ "ControlURL": "https://control.example.invalid" }""";
        }

        // Act
        var report = await StepRun.Apply(host.Step(isWindows));

        // Assert
        report.IsComplete.ShouldBeTrue(report.Failure());
        host.SignIns.ShouldBe([arguments]);
        host.Lines.ShouldBe(["To authenticate, visit:", TailscaleSignInScenario.Address]);
        host.Addresses.ShouldBe([TailscaleSignInScenario.Address]);
        await StepRun.ShouldBeSatisfied(host.Step(isWindows));
    }

    [Theory]
    [InlineData(true, ChangePrivilege.Unprivileged)]
    [InlineData(false, ChangePrivilege.Elevated)]
    public async Task A_plan_signs_nobody_in(bool isWindows, ChangePrivilege privilege)
    {
        // Arrange
        TailscaleSignInScenario host = new();

        // Act
        var observation = await StepRun.Plan(host.Step(isWindows));

        // Assert
        observation.PlannedChanges.ShouldHaveSingleItem().Privilege.ShouldBe(privilege);
        host.SignIns.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("http://login.example.invalid/a/1")]
    [InlineData("file:///C:/Windows/notepad.exe")]
    [InlineData("visit https://login.example.invalid/a/1")]
    public async Task Only_a_line_that_is_an_https_address_goes_to_the_browser(string line)
    {
        // Arrange
        TailscaleSignInScenario host = new() { Printed = [line] };

        // Act
        _ = await StepRun.Apply(host.Step());

        // Assert
        host.Lines.ShouldBe([line]);
        host.Addresses.ShouldBeEmpty();
    }

    [Theory]
    [InlineData(1, false)]
    [InlineData(0, true)]
    public async Task A_sign_in_that_does_not_connect_the_host_is_a_failure(int exitCode, bool staysSignedOut)
    {
        // Arrange
        TailscaleSignInScenario host = new() { ExitCode = exitCode, StaysSignedOut = staysSignedOut };

        // Act
        var report = await StepRun.Apply(host.Step());

        // Assert
        report.Failure().ShouldBe($"error: The sign-in to Tailscale did not finish. Its exit code is {exitCode}.");
    }

    [Theory]
    [InlineData("not ready", "Reading the state of Tailscale gave an answer that is not JSON.")]
    [InlineData("{}", "Tailscale printed a state that is not understood.")]
    [InlineData("[]", "Tailscale printed a state that is not understood.")]
    public async Task A_state_that_is_not_understood_blocks_the_step(string status, string reason)
    {
        // Arrange
        TailscaleSignInScenario host = new() { Status = status };

        // Act
        var observation = await StepRun.Plan(host.Step());

        // Assert
        observation.Reason.ShouldBe(reason);
    }

    [Fact]
    public async Task A_host_without_tailscale_blocks_the_step()
    {
        // Arrange
        TailscaleSignInScenario host = new();

        // Act
        var observation = await StepRun.Plan(host.Step(isInstalled: false));

        // Assert
        observation.Reason.ShouldBe("Tailscale is not installed.");
    }

    [Fact]
    public async Task Preferences_without_a_coordination_server_sign_nobody_in()
    {
        // Arrange
        TailscaleSignInScenario host = new() { Preferences = "{}" };

        // Act
        var report = await StepRun.Apply(host.Step());

        // Assert
        report.Failure().ShouldBe("error: Tailscale names no coordination server.");
        host.SignIns.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_line_that_arrives_asynchronously_is_shown_too()
    {
        // Arrange
        List<string> lines = [];
        await using TailscaleSignInOutput output = new((line, _) => lines.Add(line));

        // Act
        await output.WriteLineAsync("To authenticate, visit:");
        await output.WriteLineAsync((string?)null);

        // Assert
        lines.ShouldBe(["To authenticate, visit:"]);
    }

    [Fact]
    public async Task A_windows_host_opens_the_browser_and_shows_every_line()
    {
        // Arrange
        TailscaleSignInScenario host = new();
        List<string> lines = [];

        // Act
        var report = await StepRun.Apply(WorkstationSteps.TailscaleSignIn(host.Host(isWindows: true), null, lines.Add));

        // Assert
        report.IsComplete.ShouldBeTrue(report.Failure());
        lines.ShouldBe(["To authenticate, visit:", TailscaleSignInScenario.Address]);
        host.Addresses.ShouldBe([TailscaleSignInScenario.Address]);
    }

    [Fact]
    public async Task A_linux_host_signs_nobody_in_without_root()
    {
        // Arrange
        TailscaleSignInScenario host = new();

        // Act
        var report = await StepRun.Apply(WorkstationSteps.TailscaleSignIn(host.Host(isLinux: true), null, static _ => { }));

        // Assert
        report.IsComplete.ShouldBeFalse();
        host.SignIns.ShouldBeEmpty();
    }

    [Theory]
    [InlineData(false, false, "The sign-in to Tailscale needs Windows or Linux.")]
    [InlineData(true, true, "The sign-in opens your browser. Run it without administrator rights.")]
    public void A_host_that_cannot_sign_in_is_refused(bool isWindows, bool isElevated, string message)
    {
        // Arrange
        var host = new TailscaleSignInScenario().Host(isWindows: isWindows, isElevated: isElevated);
        Action create = () => _ = WorkstationSteps.TailscaleSignIn(host, null, static _ => { });

        // Act
        var exception = create.ShouldThrow<InvalidOperationException>();

        // Assert
        exception.Message.ShouldBe(message);
    }
}
