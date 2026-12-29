using System.Net;
using System.Runtime.Versioning;

namespace SharedKernel.Workstation.Tool.Tests.Component;

/// <summary>Tests the <c>wsl</c> and <c>system-files</c> commands and their exit codes.</summary>
[Trait(TestTraitNames.CapabilityName, "WorkstationCommands")]
public sealed class WslCommandTests
{
    private const string Section = """
        "wsl": {
          "conf": { "boot": { "systemd": "true" } },
          "journal": { "SystemMaxUse": "1G" },
          "health": { "processors": 8, "notifyAddress": "https://notify.example.invalid/topic" }
        },
        "systemFiles": { "files": [{ "source": "policy.json", "target": "/etc/example/policy.json" }], "otherTargets": ["/etc/example/policy.json"] }
        """;

    private const string Document = """{ "token": "example-secret" }""";
    private const string Kernel = "proc/sys/kernel/osrelease";

    [LinuxTheory]
    [InlineData("wsl conf plan", "wsl-conf: would set boot.systemd=true: install /etc/wsl.conf (SHA-256 ")]
    [InlineData("wsl journal plan", "wsl-journal: would install /etc/systemd/journald.conf.d/90-sharedkernel-workstation.conf (SHA-256 ")]
    [InlineData("system-files plan", "system-files: would install /etc/example/policy.json (SHA-256 ")]
    public async Task A_plan_reads_without_sudo_and_exits_1_for_a_difference(string command, string output)
    {
        // Arrange
        ArgumentNullException.ThrowIfNull(command);
        using WorkstationHarness harness = new(Section, static _ => new ProcessOutput(0, string.Empty));
        harness.Write(Kernel, "6.6.0-microsoft-standard-WSL2\n");
        harness.Write("policy.json", "{}\n");

        // Act
        var run = await harness.Run(command.Split(' '));

        // Assert
        run.ExitCode.ShouldBe(ToolExitCodes.Failed, run.Error);
        run.Output.ShouldStartWith(output, StringComparison.Ordinal);
        harness.Commands.ShouldNotContain(static program => program.Contains("sudo", StringComparison.Ordinal));
    }

    [LinuxTheory]
    [InlineData("wsl conf apply --allow-elevation")]
    [InlineData("wsl journal apply --allow-elevation")]
    [InlineData("system-files apply --allow-elevation")]
    public async Task An_apply_installs_through_sudo_with_an_empty_environment_and_ends_with_sudo_k(string command)
    {
        // Arrange
        ArgumentNullException.ThrowIfNull(command);
        using WorkstationHarness harness = new(Section, static _ => new ProcessOutput(0, string.Empty));
        harness.Write(Kernel, "6.6.0-microsoft-standard-WSL2\n");
        harness.Write("policy.json", "{}\n");

        // Act
        _ = await harness.Run(command.Split(' '));

        // Assert
        var privileged = harness.Commands.Where(static program => program.StartsWith("/usr/bin/sudo", StringComparison.Ordinal)).ToArray();
        privileged[0].ShouldStartWith("/usr/bin/sudo -- /usr/bin/env -i ", StringComparison.Ordinal);
        privileged[^1].ShouldBe("/usr/bin/sudo -k");
    }

    [LinuxFact]
    public async Task A_healthy_distribution_exits_0_and_sends_nothing()
    {
        // Arrange
        using RefusingServer server = new(HttpStatusCode.OK);
        using WorkstationHarness harness = new(
            Section, static run => new ProcessOutput(0, run.FileName == "/usr/bin/nproc" ? "8\n" : "# /etc/systemd/journald.conf\n[Journal]\nSystemMaxUse=1G\n"));
        harness.Write(Kernel, "6.6.0-microsoft-standard-WSL2\n");
        harness.NotificationHandler = server;
        harness.Input = Document;

        // Act
        var run = await harness.Run("wsl", "health", "--notify");

        // Assert
        run.ShouldSucceed();
        run.Output.ShouldBe("wsl-health: no problem\n");
        server.Requests.ShouldBeEmpty();
    }

    [LinuxTheory]
    [InlineData(HttpStatusCode.OK, "")]
    [InlineData(HttpStatusCode.Forbidden, "The notification was refused with status 403.\n")]
    public async Task A_problem_exits_1_and_is_sent_and_the_secret_stays_out_of_every_output(HttpStatusCode status, string error)
    {
        // Arrange
        using RefusingServer server = new(status);
        using WorkstationHarness harness = new(Section, static _ => new ProcessOutput(0, "4\n"));
        harness.Write(Kernel, "6.6.0-microsoft-standard-WSL2\n");
        harness.NotificationHandler = server;
        harness.Input = Document;

        // Act
        var run = await harness.Run("wsl", "health", "--notify");

        // Assert
        run.ExitCode.ShouldBe(ToolExitCodes.Failed);
        run.Output.ShouldContain("wsl-health: The distribution has 4 processors, and 8 are declared.", StringComparison.Ordinal);
        run.Error.ShouldBe(error);
        server.Requests.ShouldHaveSingleItem().ShouldStartWith("Bearer example-secret: The distribution has 4 processors", StringComparison.Ordinal);
        harness.Commands.Append(run.Output).ShouldNotContain(static text => text.Contains("example-secret", StringComparison.Ordinal));
    }

    [LinuxTheory]
    [InlineData(".config/sharedkernel-workstation.json")]
    [InlineData(".config")]
    [InlineData("")]
    [SupportedOSPlatform("linux")]
    public async Task A_configuration_that_another_account_can_change_never_gets_the_secret(string path)
    {
        // Arrange
        using RefusingServer server = new(HttpStatusCode.OK);
        using WorkstationHarness harness = new(Section, static _ => new ProcessOutput(0, "4\n"));
        harness.Write(Kernel, "6.6.0-microsoft-standard-WSL2\n");
        harness.NotificationHandler = server;
        harness.Input = Document;
        File.SetUnixFileMode(Path.Join(harness.Root, path), UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute | UnixFileMode.OtherWrite);

        // Act
        var notify = await harness.Run("wsl", "health", "--notify");
        var local = await harness.Run("wsl", "health");
        harness.Input = null;
        var withoutInput = await harness.Run("wsl", "health", "--notify");

        // Assert
        notify.ExitCode.ShouldBe(ToolExitCodes.NoResult);
        notify.Error.ShouldContain("decides which programs run, what an elevated command does, or where a secret goes", StringComparison.Ordinal);
        server.Requests.ShouldBeEmpty();
        local.ExitCode.ShouldBe(ToolExitCodes.NoResult);
        local.Error.ShouldBe(notify.Error);
        withoutInput.Error.ShouldBe(notify.Error, "The configuration must be checked before the secret is read.");
    }

    [LinuxTheory]
    [InlineData(""" "wsl": { "health": { "processors": 8 } } """, HttpStatusCode.OK)]
    [InlineData(""" "wsl": { "journal": { "SystemMaxUse": "1G" } } """, HttpStatusCode.Forbidden)]
    public async Task An_address_from_standard_input_gets_the_problems_and_is_never_printed(string sections, HttpStatusCode status)
    {
        // Arrange
        ArgumentNullException.ThrowIfNull(sections);
        using RefusingServer server = new(status);
        using WorkstationHarness harness = new(sections, static _ => new ProcessOutput(0, "4\n"));
        harness.Write(Kernel, "6.6.0-microsoft-standard-WSL2\n");
        harness.NotificationHandler = server;
        harness.Input = """{ "address": "https://notify.example.invalid/hidden-topic", "token": "example-secret" }""";

        // Act
        var run = await harness.Run("wsl", "health", "--notify");

        // Assert
        run.ExitCode.ShouldBe(ToolExitCodes.Failed);
        _ = server.Requests.ShouldHaveSingleItem();
        harness.Commands.Append(run.Output).Append(run.Error).ShouldNotContain(
            static text => text.Contains("hidden-topic", StringComparison.Ordinal) || text.Contains("example-secret", StringComparison.Ordinal));
    }

    [LinuxFact]
    public async Task Without_notify_a_problem_is_only_printed()
    {
        // Arrange
        using WorkstationHarness harness = new(Section, static _ => new ProcessOutput(0, "4\n"));
        harness.Write(Kernel, "6.6.0-microsoft-standard-WSL2\n");

        // Act
        var run = await harness.Run("wsl", "health");

        // Assert
        run.ExitCode.ShouldBe(ToolExitCodes.Failed);
        run.Error.ShouldBeEmpty();
    }

    [Theory]
    [InlineData(Section, null, "This command reads a JSON document from standard input. Pipe it to the command.")]
    [InlineData(Section, "example-secret", "The document of the notification is not valid JSON of its format. See line 1.")]
    [InlineData(Section, """{ "token": "two words" }""", "The document of the notification must have a secret of 1 to 1024 visible ASCII characters without spaces.")]
    [InlineData(""" "wsl": { "health": { "processors": 8 } } """, Document, "The document of the notification needs an address, because the settings have no wsl.health.notifyAddress.")]
    public async Task A_notification_that_cannot_work_exits_2_before_a_check(string sections, string? input, string error)
    {
        // Arrange
        ArgumentNullException.ThrowIfNull(sections);
        using WorkstationHarness harness = new(sections) { Input = input };

        // Act
        var run = await harness.Run("wsl", "health", "--notify");

        // Assert
        run.ShouldFail(ToolExitCodes.NoResult, error);
    }

    [Theory]
    [InlineData("wsl conf plan", "wsl")]
    [InlineData("wsl health", "wsl")]
    [InlineData("system-files plan", "systemFiles")]
    [InlineData("engine client plan", "engine.client")]
    [InlineData("engine server plan", "engine.server")]
    public async Task A_missing_section_exits_2(string command, string section)
    {
        // Arrange
        ArgumentNullException.ThrowIfNull(command);
        using WorkstationHarness harness = new(string.Empty);

        // Act
        var run = await harness.Run(command.Split(' '));

        // Assert
        run.ShouldFail(ToolExitCodes.NoResult, $".config/sharedkernel-workstation.json has no {section} section, which this command needs.");
    }
}
