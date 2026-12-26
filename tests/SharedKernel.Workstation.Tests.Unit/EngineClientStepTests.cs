using System.Runtime.Versioning;

namespace SharedKernel.Workstation.Tests.Unit;

/// <summary>Tests how <see cref="EngineClientStep"/> selects the engine for an account, and what stops it before a change.</summary>
[Trait(TestTraitNames.CapabilityName, "Engine")]
[SupportedOSPlatform("linux")]
public sealed class EngineClientStepTests
{
    private const string Endpoint = "tcp://127.0.0.1:24443";

    [LinuxFact]
    public async Task An_apply_adds_the_connection_with_its_certificates_and_sets_the_address_last()
    {
        // Arrange
        using EngineClientScenario account = new();

        // Act
        var report = await StepRun.Apply(account.Step());

        // Assert
        report.IsComplete.ShouldBeTrue(report.Failure());
        account.Added.ShouldBe(
        [
            $"system connection add --default example --tls-ca {account.Identity}/ca.pem --tls-cert {account.Identity}/cert.pem --tls-key {account.Identity}/key.pem {Endpoint}",
        ]);
        account.Writes.ShouldBe(
            ["DOCKER_CERT_PATH", "DOCKER_TLS_VERIFY", "TESTCONTAINERS_DOCKER_SOCKET_OVERRIDE", "TESTCONTAINERS_RYUK_CONTAINER_PRIVILEGED", "DOCKER_HOST"]);
        account.Values["TESTCONTAINERS_DOCKER_SOCKET_OVERRIDE"].ShouldBe("/run/user/1234/podman/podman.sock");
        account.Values["DOCKER_HOST"].ShouldBe(Endpoint);
    }

    [LinuxFact]
    public async Task Without_an_account_for_testcontainers_its_settings_stay_unset()
    {
        // Arrange
        using EngineClientScenario account = new();

        // Act
        var report = await StepRun.Apply(account.Step(new EngineDeclaration("example", 24443, EngineCertificates.ClientName, "Example")));

        // Assert
        report.IsComplete.ShouldBeTrue(report.Failure());
        account.Writes.ShouldBe(["DOCKER_CERT_PATH", "DOCKER_TLS_VERIFY", "DOCKER_HOST"]);
    }

    [LinuxFact]
    public async Task An_elevated_process_never_starts_the_podman_of_the_path()
    {
        // Arrange
        using EngineClientScenario account = new() { IsElevated = true };

        // Act
        var report = await StepRun.Apply(account.Step());

        // Assert
        report.Steps[0].Observed.Reason.ShouldBe("podman.exe comes from PATH, so this command does not run with administrator rights. Use an ordinary terminal.");
        account.Runner.Runs.ShouldBeEmpty();
        account.Writes.ShouldBeEmpty();
    }

    [LinuxFact]
    public async Task A_plan_changes_nothing()
    {
        // Arrange
        using EngineClientScenario account = new();

        // Act
        var observation = await StepRun.Plan(account.Step());

        // Assert
        observation.Descriptions()[0].ShouldBe($"make example at {Endpoint} with mutual TLS the default Podman connection");
        observation.Descriptions()[^1].ShouldBe($"set DOCKER_HOST to {Endpoint} for the account");
        account.Added.ShouldBeEmpty();
        account.Writes.ShouldBeEmpty();
    }

    [LinuxFact]
    public async Task A_variable_that_windows_refuses_leaves_the_address_unset_and_a_retry_completes()
    {
        // Arrange
        using EngineClientScenario account = new() { Refused = "DOCKER_TLS_VERIFY" };

        // Act
        var failed = await StepRun.Apply(account.Step());
        var address = account.Values.GetValueOrDefault("DOCKER_HOST");
        account.Refused = null;
        var retried = await StepRun.Apply(account.Step());

        // Assert
        failed.Failure().ShouldBe("error: The registry refused the value.");
        address.ShouldBeNull();
        retried.IsComplete.ShouldBeTrue(retried.Failure());
        account.Added.ShouldHaveSingleItem();
    }

    [LinuxFact]
    public async Task A_variable_that_windows_does_not_keep_fails_the_change()
    {
        // Arrange
        using EngineClientScenario account = new() { Dropped = "DOCKER_CERT_PATH" };

        // Act
        var report = await StepRun.Apply(account.Step());

        // Assert
        report.Failure().ShouldBe("error: DOCKER_CERT_PATH did not keep its value.");
        account.Values.ShouldBeEmpty();
    }

    [LinuxFact]
    public async Task A_connection_that_loses_its_key_sets_no_variable_and_blocks_the_next_run()
    {
        // Arrange
        using EngineClientScenario account = new() { LosesKey = true };

        // Act
        _ = await StepRun.Apply(account.Step());
        var retried = await StepRun.Apply(account.Step());

        // Assert
        retried.IsBlocked.ShouldBeTrue();
        account.Added.ShouldHaveSingleItem();
        account.Writes.ShouldBeEmpty();
    }

    [LinuxTheory]
    [InlineData("other-default", "Another Podman connection is the default.")]
    [InlineData("other-address", "exists with another address, certificate, or owner")]
    [InlineData("read-only", "exists with another address, certificate, or owner")]
    [InlineData("other-authority", "exists with another address, certificate, or owner")]
    [InlineData("other-host", "DOCKER_HOST already has another value")]
    [InlineData("context", "DOCKER_CONTEXT selects another engine.")]
    [InlineData("terminal", "CONTAINERS_CONF differs between this terminal and the account.")]
    [InlineData("no-distribution", "The WSL distribution Example is not registered for this account.")]
    [InlineData("no-list", "printed no list of connections that can be read")]
    public async Task Another_selection_blocks_the_step_before_a_change(string kind, string reason)
    {
        // Arrange
        using EngineClientScenario account = new();
        switch (kind)
        {
            case "other-default":
                account.Connections.Add(EngineClientScenario.Connection("work", Endpoint, isDefault: true));
                break;
            case "other-address":
                account.Connections.Add(EngineClientScenario.Connection("example", "ssh://server.example.invalid", isDefault: true));
                break;
            case "read-only":
                var fixedConnection = EngineClientScenario.Connection("example", Endpoint, isDefault: true);
                fixedConnection["ReadWrite"] = false;
                account.Connections.Add(fixedConnection);
                break;
            case "other-authority":
                var custom = EngineClientScenario.Connection("example", Endpoint, isDefault: true);
                custom["TLSCA"] = "custom.pem";
                account.Connections.Add(custom);
                break;
            case "other-host":
                account.Values["DOCKER_HOST"] = "tcp://server.example.invalid:2376";
                break;
            case "context":
                account.Values["DOCKER_CONTEXT"] = "remote";
                break;
            case "terminal":
                account.Terminal["CONTAINERS_CONF"] = "temporary.conf";
                break;
            case "no-distribution":
                account.Distributions = "Other\r\n";
                break;
            default:
                account.Printed = "example-output {";
                break;
        }

        // Act
        var report = await StepRun.Apply(account.Step());

        // Assert
        report.IsBlocked.ShouldBeTrue();
        report.Steps[0].Observed.Reason.ShouldContain(reason, StringComparison.Ordinal);
        account.Added.ShouldBeEmpty();
        account.Writes.ShouldBeEmpty();
    }

    [LinuxFact]
    public async Task Without_an_identity_the_step_is_blocked()
    {
        // Arrange
        using EngineClientScenario account = new(hasIdentity: false);

        // Act
        var observation = await StepRun.Plan(account.Step());

        // Assert
        observation.Reason.ShouldEndWith("has no client identity. Install one with workstation engine identity apply.", StringComparison.Ordinal);
    }

    [LinuxFact]
    public async Task Without_podman_the_step_is_blocked()
    {
        // Arrange
        using EngineClientScenario account = new();
        EngineClientStep step = new(EngineCertificates.Declaration, account.Home.Home, null, account, account.Runner);

        // Act
        var observation = await StepRun.Plan(step);

        // Assert
        observation.Reason.ShouldBe("podman.exe was not found on PATH.");
    }

    [LinuxFact]
    public void The_environment_of_a_process_outside_windows_keeps_nothing()
    {
        // Arrange
        const string name = "SHAREDKERNEL_EXAMPLE_ENGINE";
        WindowsEngineClientEnvironment environment = new();

        // Act
        environment.SetPersistent(name, "value");

        // Assert
        environment.Persistent(name).ShouldBeNull();
        environment.Session(name).ShouldBeNull();
    }
}
