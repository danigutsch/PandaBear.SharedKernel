using System.Runtime.Versioning;

namespace SharedKernel.Workstation.Tests.Unit;

/// <summary>
/// Tests <see cref="EnginePipeStep"/> with a Windows account in memory. <see cref="WindowsEnginePipeHostTests"/> has the tests of the real one,
/// which no run on Linux proves.
/// </summary>
[Trait(TestTraitNames.CapabilityName, "Engine")]
[SupportedOSPlatform("linux")]
public sealed class EnginePipeStepTests
{
    private const string DockerHost = "DOCKER_HOST";
    private const string SignInName = "SharedKernel engine pipe";

    [LinuxFact]
    public async Task One_apply_sets_up_a_new_account_and_a_second_one_finds_nothing()
    {
        // Arrange
        using EnginePipeScenario scenario = new();

        // Act
        var report = await StepRun.Apply(scenario.Step());

        // Assert
        report.IsComplete.ShouldBeTrue(report.Failure());
        scenario.Windows.Installed(EnginePipeScenario.KnownHosts).ShouldBe($"{EnginePipeScenario.Server} {EnginePipeScenario.Ecdsa(1)}\n");
        scenario.Linux.Installed(EnginePipeScenario.AuthorizedKeys).ShouldBe(EnginePipeScenario.Line);
        scenario.Host.Events.ShouldBe(["start", "variable TESTCONTAINERS_DOCKER_SOCKET_OVERRIDE", "variable TESTCONTAINERS_RYUK_CONTAINER_PRIVILEGED"]);
        scenario.Host.Variables["TESTCONTAINERS_DOCKER_SOCKET_OVERRIDE"].ShouldBe("/run/user/1234/podman/podman.sock");
        scenario.Host.Variables["TESTCONTAINERS_RYUK_CONTAINER_PRIVILEGED"].ShouldBe("true");
        scenario.Host.SignIn[SignInName].ShouldBe(
            $"\"{scenario.Windows.PathOf(EnginePipeScenario.Program)}\" pipe {scenario.Host.StateDirectory} npipe:////./pipe/docker_engine"
            + $" ssh://example@127.0.0.1:2222/run/user/1234/podman/podman.sock?secure=true {scenario.Windows.PathOf(EnginePipeScenario.Identity)}");
        await StepRun.ShouldBeSatisfied(scenario.Step());
    }

    [LinuxFact]
    public async Task A_plan_of_a_new_account_names_every_change_and_makes_none()
    {
        // Arrange
        using EnginePipeScenario scenario = new();
        scenario.Host.Variables[DockerHost] = "tcp://127.0.0.1:1234";

        // Act
        var plan = await StepRun.Plan(scenario.Step(EnginePipeScenario.Declaration("tcp://127.0.0.1:1234")));

        // Assert
        plan.Descriptions().ShouldBe(
        [
            "create the SSH key of the pipe",
            "pin the key of the SSH server in .ssh/known_hosts",
            "authorize the key in the WSL distribution Example for forwarding only",
            "start win-sshproxy.exe for the pipe docker_engine",
            "start win-sshproxy.exe when the account signs in",
            "remove the user variable DOCKER_HOST",
            "set the user variable TESTCONTAINERS_DOCKER_SOCKET_OVERRIDE to /run/user/1234/podman/podman.sock",
            "set the user variable TESTCONTAINERS_RYUK_CONTAINER_PRIVILEGED to true",
        ]);
        scenario.Host.Events.ShouldBeEmpty();
        Path.Exists(scenario.Windows.PathOf(".ssh")).ShouldBeFalse();
        Path.Exists(scenario.Linux.PathOf(".ssh")).ShouldBeFalse();
    }

    [LinuxFact]
    public async Task An_elevated_process_starts_nothing()
    {
        // Arrange
        using EnginePipeScenario scenario = new() { IsElevated = true };

        // Act
        var plan = await StepRun.Plan(scenario.Step());

        // Assert
        plan.Reason.ShouldContain("Use an ordinary terminal.", StringComparison.Ordinal);
        scenario.Runner.Runs.ShouldBeEmpty();
    }

    [LinuxTheory]
    [InlineData(false, "podman was not found on PATH.")]
    [InlineData(true, "win-sshproxy.exe is not beside the podman that PATH finds.")]
    public async Task A_missing_helper_blocks(bool hasPodman, string reason)
    {
        // Arrange
        using EnginePipeScenario scenario = new();
        scenario.Podman = hasPodman ? "/example/podman.exe" : null;

        // Act
        var plan = await StepRun.Plan(scenario.Step());

        // Assert
        plan.Reason.ShouldStartWith(reason, StringComparison.Ordinal);
    }

    [LinuxTheory]
    [InlineData("0\n", "Example\n", "must be one other than root.")]
    [InlineData("nobody\n", "Example\n", "must be one other than root.")]
    [InlineData("1000\n", "Other\n", "The WSL distribution Example is not registered for this account.")]
    public async Task A_distribution_that_cannot_be_used_blocks(string userId, string distributions, string reason)
    {
        // Arrange
        using EnginePipeScenario scenario = new() { UserId = userId, Distributions = distributions };

        // Act
        var plan = await StepRun.Plan(scenario.Step());

        // Assert
        plan.Reason.ShouldEndWith(reason, StringComparison.Ordinal);
    }

    [LinuxFact]
    public async Task No_variable_of_windows_reaches_the_distribution()
    {
        // Arrange
        using EnginePipeScenario scenario = new();

        // Act
        _ = await StepRun.Plan(scenario.HasKey().Step());

        // Assert
        scenario.Scripts.ShouldHaveSingleItem().Environment.ContainsKey("WSLENV").ShouldBeFalse();
        scenario.Scripts[0].ArgumentList.Skip(4).ShouldBe(["--exec", "/bin/sh", "-s", "--", "plan", SshKeys.Ed25519(1)]);
    }

    [LinuxFact]
    public async Task A_present_key_is_used_and_kept()
    {
        // Arrange
        using EnginePipeScenario scenario = new();
        _ = scenario.HasKey(2);

        // Act
        var report = await StepRun.Apply(scenario.Step());

        // Assert
        report.IsComplete.ShouldBeTrue(report.Failure());
        scenario.Windows.Installed(EnginePipeScenario.Identity).ShouldBe(SshKeys.Ed25519(2));
        scenario.Linux.Installed(EnginePipeScenario.AuthorizedKeys).ShouldBe(EnginePipeScenario.LineOf(2));
    }

    [LinuxFact]
    public async Task A_key_with_a_passphrase_blocks_and_is_kept()
    {
        // Arrange
        using EnginePipeScenario scenario = new() { HasPassphrase = true };
        _ = scenario.HasKey();

        // Act
        var report = await StepRun.Apply(scenario.Step());

        // Assert
        report.Steps[0].Observed.Reason.ShouldContain("is not an ed25519 key that opens without a passphrase", StringComparison.Ordinal);
        scenario.Windows.Installed(EnginePipeScenario.Identity).ShouldBe(SshKeys.Ed25519(1));
        scenario.Host.Events.ShouldBeEmpty();
    }

    [LinuxFact]
    public async Task A_key_that_opens_only_with_a_passphrase_after_its_creation_is_never_authorized()
    {
        // Arrange
        using EnginePipeScenario scenario = new() { HasPassphrase = true };

        // Act
        var report = await StepRun.Apply(scenario.Step());

        // Assert
        report.Failure().ShouldContain("opens without a passphrase", StringComparison.Ordinal);
        scenario.Scripts.ShouldBeEmpty();
    }

    [LinuxFact]
    public async Task A_key_that_appears_after_the_plan_is_kept()
    {
        // Arrange
        using EnginePipeScenario scenario = new();

        scenario.Host.AfterPlan = () => _ = scenario.HasKey(2);

        // Act
        var report = await StepRun.Apply(scenario.Step());

        // Assert
        report.Failure().ShouldEndWith("appeared after it was read, and was kept. Run the command again.", StringComparison.Ordinal);
        scenario.Windows.Installed(EnginePipeScenario.Identity).ShouldBe(SshKeys.Ed25519(2));
    }

    [LinuxTheory]
    [InlineData(EnginePipeScenario.Identity)]
    [InlineData(EnginePipeScenario.KnownHosts)]
    public async Task A_file_that_other_accounts_reach_blocks(string file)
    {
        // Arrange
        using EnginePipeScenario scenario = new();
        _ = scenario.HasKey();
        scenario.Host.Exposed = scenario.Windows.PathOf(file);

        // Act
        var plan = await StepRun.Plan(scenario.Step());

        // Assert
        plan.Reason.ShouldEndWith("is exposed.", StringComparison.Ordinal);
    }

    [LinuxFact]
    public async Task A_host_key_of_another_type_blocks()
    {
        // Arrange
        using EnginePipeScenario scenario = new() { ServerKey = $"ssh-ed25519 {SshKeys.Ed25519(1)}" };

        // Act
        var plan = await StepRun.Plan(scenario.Step());

        // Assert
        plan.Reason.ShouldEndWith("is not an ECDSA public key.", StringComparison.Ordinal);
    }

    [LinuxTheory]
    [InlineData("Program Files/other.exe", null)]
    [InlineData(EnginePipeScenario.Program, "win-sshproxy.exe podman-machine C:\\other npipe:////./pipe/docker_engine")]
    [InlineData(EnginePipeScenario.Program, null)]
    public async Task A_pipe_of_another_program_blocks_and_that_program_goes_on(string program, string? commandLine)
    {
        // Arrange
        using EnginePipeScenario scenario = new();
        PipeOwner other = new(9, scenario.Windows.PathOf(program), commandLine);
        scenario.Host.Serving = other;

        // Act
        var report = await StepRun.Apply(scenario.Step());

        // Assert
        report.Steps[0].Observed.Reason.ShouldStartWith("Another program serves the pipe docker_engine: ", StringComparison.Ordinal);
        scenario.Host.Serving.ShouldBe(other);
        scenario.Host.Events.ShouldBeEmpty();
    }

    [LinuxFact]
    public async Task A_program_that_takes_the_pipe_during_the_start_fails_the_change()
    {
        // Arrange
        using EnginePipeScenario scenario = new();
        scenario.Host.Intruder = new PipeOwner(0);

        // Act
        var report = await StepRun.Apply(scenario.Step());

        // Assert
        report.Failure().ShouldStartWith("error: Another program serves the pipe docker_engine: one that Windows does not name.", StringComparison.Ordinal);
        scenario.Host.SignIn.ShouldBeEmpty();
        scenario.Host.Variables.ShouldBeEmpty();
    }

    [LinuxFact]
    public async Task A_pipe_without_an_engine_fails_before_the_sign_in_and_the_variables()
    {
        // Arrange
        using EnginePipeScenario scenario = new() { Deadline = TimeSpan.FromMilliseconds(50) };
        scenario.Host.HasEngine = false;

        // Act
        var report = await StepRun.Apply(scenario.Step());

        // Assert
        report.Failure().ShouldStartWith("error: No engine answers at the pipe docker_engine.", StringComparison.Ordinal);
        scenario.Host.SignIn.ShouldBeEmpty();
        scenario.Host.Variables.ShouldBeEmpty();
    }

    [LinuxFact]
    public async Task A_helper_without_an_answering_engine_is_restarted()
    {
        // Arrange
        using EnginePipeScenario scenario = new();
        _ = await scenario.Converged();
        scenario.Host.HasEngine = false;

        // Act
        var plan = await StepRun.Plan(scenario.Step());

        // Assert
        plan.Descriptions().ShouldBe(["restart win-sshproxy.exe, behind which no engine answers for the pipe docker_engine"]);
    }

    [LinuxFact]
    public async Task An_own_helper_with_other_settings_is_replaced()
    {
        // Arrange
        using EnginePipeScenario scenario = new();
        _ = await scenario.Converged();
        scenario.Host.Serving = scenario.Host.Serving! with { CommandLine = scenario.Host.Serving.CommandLine!.Replace(":2222", ":2223", StringComparison.Ordinal) };
        scenario.Host.SignIn[SignInName] = "former";

        // Act
        var report = await StepRun.Apply(scenario.Step());

        // Assert
        report.IsComplete.ShouldBeTrue(report.Failure());
        scenario.Host.Events.ShouldBe(["stop", "start"]);
        await StepRun.ShouldBeSatisfied(scenario.Step());
    }

    [LinuxFact]
    public async Task A_helper_that_ran_without_a_pin_is_restarted_after_the_pin()
    {
        // Arrange
        using EnginePipeScenario scenario = new();
        _ = await scenario.Converged();
        _ = scenario.Knows(string.Empty);

        // Act
        var report = await StepRun.Apply(scenario.Step());

        // Assert
        report.IsComplete.ShouldBeTrue(report.Failure());
        scenario.Host.Events.ShouldBe(["stop", "start"]);
    }

    [LinuxFact]
    public async Task A_helper_does_not_start_when_the_pin_is_gone_again()
    {
        // Arrange
        using EnginePipeScenario scenario = new();
        _ = await scenario.Converged();
        scenario.Host.Serving = null;
        scenario.Host.AfterPlan = () => _ = scenario.Knows(string.Empty);

        // Act
        var report = await StepRun.Apply(scenario.Step());

        // Assert
        report.Failure().ShouldEndWith("would accept every server, and was not started.", StringComparison.Ordinal);
        scenario.Host.Events.ShouldBeEmpty();
    }

    [LinuxTheory]
    [InlineData(DockerHost, "tcp://198.51.100.7:1234", "Remove it, or add its value to retiredDockerHosts.")]
    [InlineData("TESTCONTAINERS_DOCKER_SOCKET_OVERRIDE", "/other.sock", "Remove it, or set it to /run/user/1234/podman/podman.sock.")]
    [InlineData("TESTCONTAINERS_RYUK_CONTAINER_PRIVILEGED", "false", "Remove it, or set it to true.")]
    public async Task A_variable_with_an_unknown_value_blocks_before_every_change(string name, string value, string advice)
    {
        // Arrange
        using EnginePipeScenario scenario = new();
        scenario.Host.Variables[name] = value;

        // Act
        var report = await StepRun.Apply(scenario.Step(EnginePipeScenario.Declaration("tcp://127.0.0.1:1234")));

        // Assert
        report.Steps[0].Observed.Reason.ShouldBe($"The user variable {name} has a value that this command does not replace. {advice}");
        scenario.Host.Events.ShouldBeEmpty();
        scenario.Host.Variables[name].ShouldBe(value);
    }

    [LinuxFact]
    public async Task A_docker_host_variable_of_the_whole_host_blocks()
    {
        // Arrange
        using EnginePipeScenario scenario = new();
        scenario.Host.MachineVariables[DockerHost] = "tcp://127.0.0.1:1234";

        // Act
        var plan = await StepRun.Plan(scenario.Step(EnginePipeScenario.Declaration("tcp://127.0.0.1:1234")));

        // Assert
        plan.Reason.ShouldEndWith("An administrator must remove it.", StringComparison.Ordinal);
    }

    [LinuxFact]
    public async Task A_retired_docker_host_variable_is_removed_and_kept_when_it_changes()
    {
        // Arrange
        using EnginePipeScenario scenario = new();
        _ = await scenario.Converged();
        scenario.Host.Variables[DockerHost] = "tcp://127.0.0.1:1234";
        scenario.Host.AfterPlan = () => scenario.Host.Variables[DockerHost] = "other";
        var step = scenario.Step(EnginePipeScenario.Declaration("tcp://127.0.0.1:1234"));

        // Act
        var changed = await StepRun.Apply(step);
        scenario.Host.Variables[DockerHost] = "tcp://127.0.0.1:1234";
        var removed = await StepRun.Apply(step);

        // Assert
        changed.Failure().ShouldBe("error: The user variable DOCKER_HOST changed after it was read, and was kept. Run the command again.");
        removed.IsComplete.ShouldBeTrue(removed.Failure());
        scenario.Host.Variables.ContainsKey(DockerHost).ShouldBeFalse();
    }

    [LinuxTheory]
    [InlineData("server.example.invalid", "example", "engine.client.host must be 127.0.0.1 or ::1.")]
    [InlineData("127.0.0.1", "root", "engine.client.user must be another account.")]
    public void A_client_of_another_host_or_of_root_is_refused(string host, string user, string reason)
    {
        // Arrange
        using EnginePipeScenario scenario = new();
        Action create = () => _ = new EnginePipeStep(
            EnginePipeScenario.Declaration(), EnginePipeScenario.Client(host, user), scenario.Windows.Home, null, scenario.Host, scenario.Runner,
            static (_, _, _) => throw new InvalidOperationException("Nothing runs."))
        {
            IsElevated = false,
        };

        // Act
        var exception = create.ShouldThrow<ArgumentException>();

        // Assert
        exception.Message.ShouldContain(reason, StringComparison.Ordinal);
    }

    [LinuxFact]
    public async Task An_own_helper_that_accepts_nothing_yet_is_restarted()
    {
        // Arrange
        using EnginePipeScenario scenario = new();
        _ = await scenario.Converged();
        scenario.Host.IsBusy = true;

        // Act
        var report = await StepRun.Apply(scenario.Step());

        // Assert
        report.IsComplete.ShouldBeTrue(report.Failure() ?? report.Steps[0].Observed.Reason);
        scenario.Host.Events.ShouldBe(["stop", "start"]);
    }

    [LinuxTheory]
    [InlineData(null)]
    [InlineData("win-sshproxy.exe podman-machine C:\\other npipe:////./pipe/docker_engine")]
    public async Task A_busy_pipe_of_an_unknown_program_blocks(string? recorded)
    {
        // Arrange
        using EnginePipeScenario scenario = new();
        scenario.Host.Serving = new PipeOwner(9, "/example/other.exe", "other.exe");
        scenario.Host.IsBusy = true;
        scenario.Host.Record = recorded is null ? null : new PipeOwner(8, scenario.Windows.PathOf(EnginePipeScenario.Program), recorded);

        // Act
        var report = await StepRun.Apply(scenario.Step());

        // Assert
        report.Steps[0].Observed.Reason.ShouldBe("The pipe docker_engine is busy, so its program is not known. Run the command again.");
        scenario.Host.Events.ShouldBeEmpty();
    }

    [LinuxFact]
    public async Task A_busy_pipe_is_not_that_of_an_own_helper_with_another_name()
    {
        // Arrange
        using EnginePipeScenario scenario = new();
        _ = await scenario.Converged();
        scenario.Host.IsBusy = true;

        // Act
        var plan = await StepRun.Plan(scenario.Step(EnginePipeScenario.Named("other_engine")));

        // Assert
        plan.Reason.ShouldStartWith("The pipe other_engine is busy", StringComparison.Ordinal);
    }

    [LinuxFact]
    public async Task A_pipe_that_refuses_the_account_belongs_to_another_program()
    {
        // Arrange
        using EnginePipeScenario scenario = new();
        _ = await scenario.Converged();
        scenario.Host.Serving = new PipeOwner(0);

        // Act
        var plan = await StepRun.Plan(scenario.Step());

        // Assert
        plan.Reason.ShouldStartWith("Another program serves the pipe docker_engine", StringComparison.Ordinal);
    }

    [LinuxFact]
    public async Task An_own_helper_of_a_former_podman_is_replaced()
    {
        // Arrange
        using EnginePipeScenario scenario = new();
        _ = await scenario.Converged();
        var serving = scenario.Host.Serving!;
        scenario.Host.Serving = serving with { Program = "/former/win-sshproxy.exe", CommandLine = serving.CommandLine!.Replace(serving.Program!, "/former/win-sshproxy.exe", StringComparison.Ordinal) };

        // Act
        var report = await StepRun.Apply(scenario.Step());

        // Assert
        report.IsComplete.ShouldBeTrue(report.Failure() ?? report.Steps[0].Observed.Reason);
        scenario.Host.Events.ShouldBe(["stop", "start"]);
    }

    [LinuxFact]
    public async Task A_helper_that_other_accounts_can_change_blocks()
    {
        // Arrange
        using EnginePipeScenario scenario = new();
        scenario.ExposeProgram();

        // Act
        var plan = await StepRun.Plan(scenario.Step());

        // Assert
        plan.Reason.ShouldEndWith("is exposed.", StringComparison.Ordinal);
    }

    [LinuxTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_helper_that_becomes_changeable_is_neither_started_nor_registered(bool afterStart)
    {
        // Arrange
        using EnginePipeScenario scenario = new();
        scenario.Host.AfterPlan = afterStart ? null : scenario.ExposeProgram;
        scenario.Host.AfterStart = afterStart ? scenario.ExposeProgram : null;

        // Act
        var report = await StepRun.Apply(scenario.Step());

        // Assert
        report.Failure().ShouldEndWith("is exposed.", StringComparison.Ordinal);
        scenario.Host.Events.ShouldBe(afterStart ? ["start"] : []);
        scenario.Host.SignIn.ShouldBeEmpty();
    }

    [LinuxTheory]
    [InlineData(null)]
    [InlineData("/another/home")]
    public async Task Another_home_directory_of_the_process_blocks(string? profile)
    {
        // Arrange
        using EnginePipeScenario scenario = new();
        scenario.Host.Profile = profile;

        // Act
        var plan = await StepRun.Plan(scenario.Step());

        // Assert
        plan.Reason.ShouldBe("USERPROFILE does not name the home directory of the account, so the helper would read other known servers. Start the command in an ordinary terminal.");
    }

    [LinuxFact]
    public async Task The_helper_gets_the_home_directory_and_nothing_else_of_this_process()
    {
        // Arrange
        using EnginePipeScenario scenario = new();
        scenario.Host.Profile = scenario.Windows.Home.ToUpperInvariant() + "/";

        // Act
        var report = await StepRun.Apply(scenario.Step());

        // Assert
        report.IsComplete.ShouldBeTrue(report.Failure() ?? report.Steps[0].Observed.Reason);
        var started = scenario.Host.Started.ShouldNotBeNull();
        started.Environment["USERPROFILE"].ShouldBe(scenario.Windows.Home);
        started.StartDetached.ShouldBeTrue();
        started.InheritedHandles.ShouldNotBeNull().ShouldBeEmpty();
    }

    [LinuxFact]
    public async Task A_helper_that_ends_fails_the_change_at_once()
    {
        // Arrange
        using EnginePipeScenario scenario = new();
        scenario.Host.EndsAtOnce = true;

        // Act
        var report = await StepRun.Apply(scenario.Step());

        // Assert
        report.Failure().ShouldStartWith("error: win-sshproxy.exe ended before an engine answered.", StringComparison.Ordinal);
    }

    [LinuxFact]
    public async Task A_question_without_an_answer_ends_at_the_deadline()
    {
        // Arrange
        using EnginePipeScenario scenario = new() { Deadline = TimeSpan.FromMilliseconds(50) };
        scenario.Host.Hangs = true;

        // Act
        var report = await StepRun.Apply(scenario.Step()).WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);

        // Assert
        report.Failure().ShouldStartWith("error: No engine answers at the pipe docker_engine.", StringComparison.Ordinal);
    }

    [LinuxTheory]
    [InlineData("npipe://./pipe/other_engine")]
    [InlineData("npipe:////./pipe/other_engine")]
    public async Task A_docker_host_variable_that_names_the_pipe_is_kept(string value)
    {
        // Arrange
        using EnginePipeScenario scenario = new();
        scenario.Host.Variables[DockerHost] = value;
        var step = scenario.Step(EnginePipeScenario.Named("other_engine"));

        // Act
        var report = await StepRun.Apply(step);

        // Assert
        report.IsComplete.ShouldBeTrue(report.Failure() ?? report.Steps[0].Observed.Reason);
        scenario.Host.Variables[DockerHost].ShouldBe(value);
        await StepRun.ShouldBeSatisfied(step);
    }

    [LinuxTheory]
    [InlineData(null)]
    [InlineData("tcp://127.0.0.1:1234")]
    public async Task A_pipe_with_another_name_needs_the_docker_host_variable(string? former)
    {
        // Arrange
        using EnginePipeScenario scenario = new();
        if (former is not null)
        {
            scenario.Host.Variables[DockerHost] = former;
        }

        // Act
        var report = await StepRun.Apply(scenario.Step(EnginePipeScenario.Named("other_engine", "tcp://127.0.0.1:1234")));

        // Assert
        report.IsComplete.ShouldBeTrue(report.Failure() ?? report.Steps[0].Observed.Reason);
        scenario.Host.Variables[DockerHost].ShouldBe("npipe://./pipe/other_engine");
    }

    [LinuxTheory]
    [InlineData("DOCKER_TLS", false)]
    [InlineData("DOCKER_TLS_VERIFY", false)]
    [InlineData("DOCKER_CONTEXT", false)]
    [InlineData("DOCKER_TLS", true)]
    [InlineData("DOCKER_TLS_VERIFY", true)]
    [InlineData("DOCKER_CONTEXT", true)]
    public async Task A_variable_that_leads_programs_past_the_pipe_blocks(string name, bool isOfMachine)
    {
        // Arrange
        using EnginePipeScenario scenario = new();
        (isOfMachine ? scenario.Host.MachineVariables : scenario.Host.Variables)[name] = "example-value";

        // Act
        var plan = await StepRun.Plan(scenario.Step());

        // Assert
        plan.Reason.ShouldStartWith($"The variable {name} ", StringComparison.Ordinal);
        plan.Reason.ShouldNotContain("example-value", StringComparison.Ordinal);
    }

    [LinuxTheory]
    [InlineData("npipe://./pipe/docker_engine", false)]
    [InlineData("npipe:////./pipe/docker_engine", false)]
    [InlineData("npipe://./pipe/docker_engine", true)]
    [InlineData("npipe:////./pipe/docker_engine", true)]
    public async Task A_docker_host_variable_that_names_the_default_pipe_blocks(string value, bool isOfMachine)
    {
        // Arrange
        using EnginePipeScenario scenario = new();
        (isOfMachine ? scenario.Host.MachineVariables : scenario.Host.Variables)[DockerHost] = value;

        // Act
        var report = await StepRun.Apply(scenario.Step());

        // Assert
        report.IsBlocked.ShouldBeTrue();
        report.Steps[0].Observed.Reason.ShouldNotBeNull().ShouldContain(DockerHost, StringComparison.Ordinal);
        scenario.Host.Events.ShouldBeEmpty();
    }

    [LinuxTheory]
    [InlineData("docker_engine", "npipe://./pipe/docker_engine", null)]
    [InlineData("docker_engine", "npipe:////./pipe/docker_engine", null)]
    [InlineData("other_engine", "npipe:////./pipe/other_engine", "npipe://./pipe/other_engine")]
    [InlineData("other_engine", "npipe://./pipe/other_engine", "npipe://./pipe/other_engine")]
    public async Task A_retired_docker_host_variable_goes_also_when_it_names_the_pipe(string name, string retired, string? expected)
    {
        // Arrange
        using EnginePipeScenario scenario = new();
        scenario.Host.Variables[DockerHost] = retired;
        var step = scenario.Step(EnginePipeScenario.Named(name, retired));

        // Act
        var report = await StepRun.Apply(step);

        // Assert
        report.IsComplete.ShouldBeTrue(report.Failure() ?? report.Steps[0].Observed.Reason);
        scenario.Host.UserVariable(DockerHost).ShouldBe(expected);
        await StepRun.ShouldBeSatisfied(step);
    }
}
