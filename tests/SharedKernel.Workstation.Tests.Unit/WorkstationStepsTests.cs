using System.Runtime.Versioning;
using static SharedKernel.Workstation.Tests.Unit.ConvergeScenario;

namespace SharedKernel.Workstation.Tests.Unit;

/// <summary>Tests which step <see cref="WorkstationSteps"/> creates for each section, and when it refuses to create one.</summary>
[Trait(TestTraitNames.CapabilityName, "Converge")]
[SupportedOSPlatform("linux")]
public sealed class WorkstationStepsTests
{
    [LinuxFact]
    public async Task Each_section_has_its_step()
    {
        // Arrange
        using ConvergeScenario host = new(EverySection);
        var steps = await host.Steps();

        // Act
        IConvergenceStep[] created =
        [
            steps.HomeFiles(), steps.WslConf(), steps.WslJournal(), steps.Account(), steps.SystemFiles(), steps.SystemdDropIns(), steps.MarkerFiles(),
            steps.CpuPackages(), steps.Ufw(), steps.LanRoute(), steps.SshListener(), steps.LibvirtNetworks(), steps.Dconf(), steps.UserUnits(), steps.EngineServer(),
            steps.EnginePipe(), steps.EngineClient(), steps.EngineLocal(), steps.AcPower(), steps.HyperVFirewall("Example"), steps.LoopbackOrder(), steps.DynamicPorts(), steps.Tailscale(), steps.Fonts(), steps.WslBoot("Example"),
        ];

        // Assert
        created.Select(static step => step.Name).ShouldBe(
        [
            "home-files", "wsl-conf", "wsl-journal", "account", "system-files", "systemd-dropins", "marker-files", "cpu-packages", "ufw", "lan-route", "ssh-listener",
            "libvirt-network", "dconf", "units", "engine-server", "engine-pipe", "engine-client", "engine-local", "power", "hyperv-firewall", "loopback-order", "dynamic-ports", "tailscale", "fonts", "wsl-boot",
        ]);
    }

    [LinuxTheory]
    [InlineData("sandboxbr0", true)]
    [InlineData("eth0", false)]
    public async Task The_ufw_step_leaves_only_the_bridge_of_the_declared_guest_to_the_guest(string device, bool isComplete)
    {
        // Arrange
        using ConvergeScenario host = new(Ufw, $"\"guestVm\": {GuestSettings.With(string.Empty, null)}") { FirstRow = $"Anywhere on {device} DENY Anywhere" };
        var steps = await host.Steps();

        // Act
        var report = await StepRun.Apply(steps.Ufw());

        // Assert
        report.IsComplete.ShouldBe(isComplete);
        report.IsBlocked.ShouldBe(!isComplete);
    }

    [LinuxFact]
    public async Task A_section_that_is_not_declared_has_no_step()
    {
        // Arrange
        using ConvergeScenario host = new();
        var steps = await host.Steps();
        Action create = () => _ = steps.UserUnits();

        // Act
        var exception = create.ShouldThrow<InvalidOperationException>();

        // Assert
        exception.Message.ShouldBe(".config/sharedkernel-workstation.json has no userUnits section, which this command needs.");
    }

    [LinuxFact]
    public async Task A_listener_of_another_account_has_no_step()
    {
        // Arrange
        using ConvergeScenario host = new(Listener) { LoginName = "other" };
        var steps = await host.Steps();
        Action create = () => _ = steps.SshListener();

        // Act
        var exception = create.ShouldThrow<InvalidOperationException>();

        // Assert
        exception.Message.ShouldBe("sshListener.account must be the account that runs the command.");
    }

    [LinuxFact]
    public async Task Dconf_keys_have_no_step_with_administrator_rights()
    {
        // Arrange
        using ConvergeScenario host = new(Dconf) { IsElevated = true };
        var steps = await host.Steps();
        Action create = () => _ = steps.Dconf();

        // Act
        var exception = create.ShouldThrow<InvalidOperationException>();

        // Assert
        exception.Message.ShouldBe("This command changes what belongs to your account. Run it without administrator rights.");
    }

    [LinuxFact]
    public async Task Home_files_need_a_home_directory()
    {
        // Arrange
        using ConvergeScenario host = new(HomeFiles) { Home = string.Empty };
        var steps = await host.Steps();
        Action create = () => _ = steps.HomeFiles();

        // Act
        var exception = create.ShouldThrow<InvalidOperationException>();

        // Assert
        exception.Message.ShouldBe("The account has no home directory.");
    }

    [LinuxFact]
    public async Task Home_files_get_the_runtime_directory_and_the_private_files_of_the_host()
    {
        // Arrange
        using ConvergeScenario host = new(
            PrivateFiles, """ "homeFiles": { "files": [{ "source": "agent.json", "target": "new/agent.json", "kind": "json-settings" }] } """);
        host.Write("agent.json", """{ "set": { "a": "{{runtimeDirectory}}", "b": [{ "$host": "undelivered" }] } }""");
        var steps = await host.Steps();
        var step = steps.HomeFiles();

        // Act
        var report = await StepRun.Apply(step);

        // Assert
        report.IsComplete.ShouldBeTrue(report.Steps[0].Observed.Reason ?? report.Failure());
        var content = await File.ReadAllTextAsync(Path.Join(host.Root, "new/agent.json"), TestContext.Current.CancellationToken);
        content.ShouldContain($"\"{host.Root}\"", StringComparison.Ordinal);
        step.Notes.ShouldHaveSingleItem().ShouldContain("$host for undelivered was left out", StringComparison.Ordinal);
    }

    [LinuxTheory]
    [InlineData("new/tool.conf")]
    [InlineData("new/alias.conf")]
    public async Task Root_never_installs_a_file_that_home_files_writes(string source)
    {
        // Arrange
        using ConvergeScenario host = new(
            HomeFiles, $$""" "systemFiles": { "files": [{ "source": "{{source}}", "target": "/etc/dconf/db/example.d/50-example" }] } """);
        var steps = await host.Steps();
        Action create = () => _ = steps.SystemFiles();

        // Act
        var exception = create.ShouldThrow<InvalidOperationException>();

        // Assert
        exception.Message.ShouldBe($"homeFiles writes {source}, which is a source of systemFiles. Root installs only what the repository itself holds.");
    }

    [LinuxTheory]
    [InlineData("new/tool.conf")]
    [InlineData("new/alias.conf")]
    public async Task The_listener_never_gets_settings_that_home_files_writes(string source)
    {
        // Arrange
        using ConvergeScenario host = new(HomeFiles, $$""" "sshListener": { "port": 2222, "account": "example", "hardening": "{{source}}" } """);
        var steps = await host.Steps();
        Action create = () => _ = steps.SshListener();

        // Act
        var exception = create.ShouldThrow<InvalidOperationException>();

        // Assert
        exception.Message.ShouldBe($"homeFiles writes {source}, which is a source of sshListener. Root installs only what the repository itself holds.");
    }

    [LinuxTheory]
    [InlineData("new/token")]
    [InlineData("receipt")]
    public async Task Root_never_installs_a_file_that_private_files_writes(string source)
    {
        // Arrange
        using ConvergeScenario host = new(
            PrivateFiles,
            $$""" "sshListener": { "port": 2222, "account": "example", "hardening": "{{source}}" } """,
            $$""" "systemFiles": { "files": [{ "source": "{{source}}", "target": "/etc/dconf/db/example.d/50-example" }] } """);
        var steps = await host.Steps();
        Action listen = () => _ = steps.SshListener();
        Action install = () => _ = steps.SystemFiles();

        // Act
        var listener = listen.ShouldThrow<InvalidOperationException>();
        var files = install.ShouldThrow<InvalidOperationException>();

        // Assert
        listener.Message.ShouldBe($"privateFiles writes {source}, which is a source of sshListener. Root installs only what the repository itself holds.");
        files.Message.ShouldBe($"privateFiles writes {source}, which is a source of systemFiles. Root installs only what the repository itself holds.");
    }

    [LinuxTheory]
    [InlineData(".ssh/example.conf", "sshClient")]
    [InlineData(".ssh/example_hosts", "sshClient")]
    [InlineData(".ssh/config", "sshClient")]
    [InlineData(".ssh/authorized_keys", "authorizedKeys")]
    [InlineData(".ssh/.example-recovery/pending", "authorizedKeys")]
    public async Task Root_never_installs_a_file_that_a_document_writes(string source, string writer)
    {
        // Arrange
        using ConvergeScenario host = new(SshClient, AuthorizedKeys, InstalledFrom(source));
        var steps = await host.Steps();
        Action create = () => _ = steps.SystemFiles();

        // Act
        var exception = create.ShouldThrow<InvalidOperationException>();

        // Assert
        exception.Message.ShouldBe($"{writer} writes {source}, which is a source of systemFiles. Root installs only what the repository itself holds.");
    }

    [LinuxTheory]
    [InlineData("New/Tool.conf")]
    [InlineData("linked.conf")]
    [InlineData("links/example")]
    public async Task Root_never_installs_another_name_of_a_file_that_home_files_writes(string source)
    {
        // Arrange
        const string homeFiles = """
            "homeFiles": {
              "files": [{ "source": "tool.conf", "target": "new/tool.conf", "kind": "managed" }],
              "linkDirectory": "links", "links": [{ "name": "example", "target": "/example/tool" }]
            }
            """;
        using ConvergeScenario host = new(homeFiles, InstalledFrom(source));
        _ = File.CreateSymbolicLink(Path.Join(host.Root, "linked.conf"), Path.Join(host.Root, "new/tool.conf"));
        var steps = await host.Steps();
        Action create = () => _ = steps.SystemFiles();

        // Act
        var exception = create.ShouldThrow<InvalidOperationException>();

        // Assert
        exception.Message.ShouldBe($"homeFiles writes {source}, which is a source of systemFiles. Root installs only what the repository itself holds.");
    }

    [LinuxFact]
    public async Task A_guest_is_never_made_from_a_file_that_home_files_writes()
    {
        // Arrange
        using ConvergeScenario host = new(HomeFiles, $""" "guestVm": {GuestSettings.With("guest.cloudInit", "\"new/tool.conf\"")} """);
        var steps = await host.Steps();
        Action create = () => _ = GuestVmSteps.Create(steps);

        // Act
        var exception = create.ShouldThrow<InvalidOperationException>();

        // Assert
        exception.Message.ShouldBe("homeFiles writes new/tool.conf, which is a source of guestVm. Root installs only what the repository itself holds.");
    }

    [LinuxFact]
    public async Task Home_files_below_another_directory_do_not_hold_back_system_files()
    {
        // Arrange
        using TemporaryDirectory home = new();
        using ConvergeScenario host = new(
            HomeFiles, """ "systemFiles": { "files": [{ "source": "new/tool.conf", "target": "/etc/dconf/db/example.d/50-example" }] } """);
        host.Home = home.Path;
        var steps = await host.Steps();

        // Act
        var step = steps.SystemFiles();

        // Assert
        step.Name.ShouldBe("system-files");
    }

    [LinuxFact]
    public void The_current_host_is_the_one_that_runs_the_process()
    {
        // Act
        var host = WorkstationHost.Current();

        // Assert
        host.IsLinux.ShouldBeTrue();
        host.IsWindows.ShouldBeFalse();
        host.Account.ShouldBe(Environment.UserName);
        host.SystemRoot.ShouldBe("/");
        Path.IsPathFullyQualified(host.FindPodman() ?? "/").ShouldBeTrue();
        Record.Exception(() => host.OpenPowerStore("SOFTWARE\\Example")).ShouldBeOfType<InvalidOperationException>().Message
            .ShouldBe("The power schemes need Windows.");
    }
}
