using System.Runtime.Versioning;

namespace SharedKernel.Workstation.Tests.Unit;

/// <summary>Tests how <see cref="EngineServerStep"/> serves the engine, and what stops it before a change.</summary>
[Trait(TestTraitNames.CapabilityName, "Engine")]
[SupportedOSPlatform("linux")]
public sealed class EngineServerStepTests
{
    private const string Restart = "restart sharedkernel-engine.service";

    [LinuxFact]
    public async Task An_apply_starts_the_socket_and_then_the_unit_and_is_then_satisfied()
    {
        // Arrange
        using var host = EngineServerScenario.WithIdentity();

        // Act
        var report = await StepRun.Apply(host.Step());

        // Assert
        report.IsComplete.ShouldBeTrue(report.Failure());
        host.Changes.ShouldBe(["daemon-reload", "enable --now podman.socket", "enable sharedkernel-engine.service", Restart]);
    }

    [LinuxFact]
    public async Task The_unit_accepts_only_tls_with_a_client_certificate_at_the_loopback_address()
    {
        // Arrange
        using var host = await EngineServerScenario.Serving();

        // Act
        var command = host.Home.Installed(EngineServerScenario.Unit).Split('\n').ShouldHaveSingleItem(static line => line.StartsWith("ExecStart=", StringComparison.Ordinal));

        // Assert
        command.ShouldBe(
            "ExecStart=/usr/bin/socat OPENSSL-LISTEN:24443,pf=ip4,bind=127.0.0.1,reuseaddr,fork,cert=server.pem,key=server-key.pem,cafile=ca.pem,"
            + "verify=1,commonname=example-client,min-proto-version=TLS1.2 UNIX-CONNECT:%t/podman/podman.sock");
    }

    [LinuxFact]
    public async Task A_plan_describes_the_change_and_runs_nothing_that_changes()
    {
        // Arrange
        using var host = EngineServerScenario.WithIdentity();

        // Act
        var observation = await StepRun.Plan(host.Step());

        // Assert
        observation.Descriptions().ShouldBe(["serve podman.socket at tcp://127.0.0.1:24443 with mutual TLS"]);
        host.Changes.ShouldBeEmpty();
        File.Exists(host.Home.PathOf(EngineServerScenario.Unit)).ShouldBeFalse();
    }

    [LinuxFact]
    public async Task A_restart_that_fails_is_repeated_by_the_next_run()
    {
        // Arrange
        using var host = EngineServerScenario.WithIdentity();
        host.Fails = Restart;

        // Act
        var failed = await StepRun.Apply(host.Step());
        var retried = await StepRun.Apply(host.Step());

        // Assert
        failed.Failure().ShouldBe($"error: systemctl --user {Restart} failed with exit code 1. Job failed.");
        retried.IsComplete.ShouldBeTrue(retried.Failure());
        host.Changes.Count(static command => command == Restart).ShouldBe(2);
    }

    [LinuxFact]
    public async Task A_new_identity_restarts_the_unit()
    {
        // Arrange
        using var host = await EngineServerScenario.Serving();
        host.Home.Install(EngineCertificates.Identity(EngineRole.Server));

        // Act
        var report = await StepRun.Apply(host.Step());

        // Assert
        report.IsComplete.ShouldBeTrue(report.Failure());
        host.Changes.Count(static command => command == Restart).ShouldBe(2);
    }

    [LinuxFact]
    public async Task Another_port_replaces_the_unit_that_the_step_wrote()
    {
        // Arrange
        using var host = await EngineServerScenario.Serving();
        EngineDeclaration changed = new("example", 24_444, EngineCertificates.ClientName, "Example");

        // Act
        var report = await StepRun.Apply(host.Step(changed));

        // Assert
        report.IsComplete.ShouldBeTrue(report.Failure());
        host.Home.Installed(EngineServerScenario.Unit).ShouldContain("OPENSSL-LISTEN:24444,", StringComparison.Ordinal);
    }

    [LinuxFact]
    public async Task A_socket_that_disappeared_is_restarted_without_the_unit()
    {
        // Arrange
        using var host = await EngineServerScenario.Serving();
        host.SocketEntry = null;

        // Act
        var report = await StepRun.Apply(host.Step());

        // Assert
        report.IsComplete.ShouldBeTrue(report.Failure());
        host.Changes[^1].ShouldBe("restart podman.socket");
    }

    [LinuxFact]
    public async Task Another_file_in_the_place_of_the_socket_fails_the_change()
    {
        // Arrange
        using var host = await EngineServerScenario.Serving();
        host.SocketEntry = false;

        // Act
        var report = await StepRun.Apply(host.Step());

        // Assert
        report.Failure().ShouldEndWith("is not a socket. Check it and remove it first.", StringComparison.Ordinal);
    }

    [LinuxTheory]
    [InlineData("root", "The engine is served by an ordinary account, not by root.")]
    [InlineData("drop-in", "sharedkernel-engine.service has settings outside")]
    [InlineData("no-podman", "The user manager has no podman.socket. Install Podman first.")]
    [InlineData("other-listen", "podman.socket must listen only at")]
    [InlineData("changed-unit", "has changes that this step did not write")]
    [InlineData("open-key", "must give no other account access")]
    public async Task A_state_that_the_step_did_not_create_blocks_it_before_a_change(string kind, string reason)
    {
        // Arrange
        using var host = await EngineServerScenario.Serving();
        var before = host.Changes.Length;
        host.IsRoot = kind == "root";
        host.DropIns = kind == "drop-in" ? "/tmp/example.conf" : string.Empty;
        host.HasPodman = kind != "no-podman";
        host.Listen = kind == "other-listen" ? "/run/example.sock (Stream)" : host.Listen;
        host.Home.WithInstalled(kind == "changed-unit" ? EngineServerScenario.Unit : "unrelated", "# my own\n");
        File.SetUnixFileMode(
            host.Home.PathOf($"{EngineHome.Active}/server-key.pem"), kind == "open-key" ? HomeFileModes.OwnerOnly | UnixFileMode.GroupRead : HomeFileModes.OwnerOnly);

        // Act
        var report = await StepRun.Apply(host.Step());

        // Assert
        report.IsBlocked.ShouldBeTrue();
        report.Steps[0].Observed.Reason.ShouldContain(reason, StringComparison.Ordinal);
        host.Changes.Length.ShouldBe(before);
    }

    [LinuxFact]
    public async Task Without_an_identity_no_port_is_opened()
    {
        // Arrange
        using EngineServerScenario host = new();

        // Act
        var report = await StepRun.Apply(host.Step());

        // Assert
        report.Steps[0].Observed.Reason.ShouldEndWith("has no server identity. Install one with workstation engine identity apply.", StringComparison.Ordinal);
        host.Changes.ShouldBeEmpty();
    }

    [LinuxFact]
    public async Task Without_a_runtime_directory_the_step_is_blocked()
    {
        // Arrange
        using var host = EngineServerScenario.WithIdentity();
        EngineServerStep step = new(EngineCertificates.Declaration, host.Home.Home, null, host.Runner) { IsRoot = false };

        // Act
        var observation = await StepRun.Plan(step);

        // Assert
        observation.Reason.ShouldBe("XDG_RUNTIME_DIR is not set, so the account has no systemd user manager.");
    }

    [Theory]
    [InlineData("-example", 24443, "example-client", "Example", 1u, "connection must be")]
    [InlineData("example", 80, "example-client", "Example", 1u, "port must be")]
    [InlineData("example", 24443, "example,verify=0", "Example", 1u, "clientName must be")]
    [InlineData("example", 24443, "example-client", " ", 1u, "distribution must be")]
    [InlineData("example", 24443, "example-client", "Example", 0u, "testcontainersUserId must be")]
    public void An_invalid_declaration_is_refused(string connection, int port, string client, string distribution, uint user, string message)
    {
        // Arrange
        EngineDeclaration declaration = new(connection, port, client, distribution, user);
        Action create = () => _ = new EngineServerStep(declaration, "/home/example", null, ScriptedProcessRunner.InOrder());

        // Act
        var exception = create.ShouldThrow<ArgumentException>();

        // Assert
        exception.Message.ShouldStartWith(message, StringComparison.Ordinal);
    }
}
