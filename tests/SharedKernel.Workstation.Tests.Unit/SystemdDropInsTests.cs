using System.Runtime.Versioning;

namespace SharedKernel.Workstation.Tests.Unit;

/// <summary>Tests which drop-in files <see cref="SystemdDropInsStep"/> accepts and installs.</summary>
[Trait(TestTraitNames.CapabilityName, "SystemdDropIns")]
[SupportedOSPlatform("linux")]
public sealed class SystemdDropInsTests
{
    [LinuxFact]
    public async Task An_apply_installs_the_file_reloads_systemd_and_is_then_satisfied()
    {
        // Arrange
        using DropInScenario host = new();

        // Act
        var report = await StepRun.Apply(host.Step());

        // Assert
        report.IsComplete.ShouldBeTrue(report.Failure());
        host.System.Read(DropInScenario.Target).ShouldBe(DropInScenario.Content);
        host.System.Commands.ShouldBe([$"install 0644 /{DropInScenario.Target}", "systemctl daemon-reload"]);
        await StepRun.ShouldBeSatisfied(host.Step());
    }

    [LinuxFact]
    public async Task A_plan_shows_the_file_and_changes_nothing()
    {
        // Arrange
        using DropInScenario host = new();

        // Act
        var observation = await StepRun.Plan(host.Step());

        // Assert
        var description = observation.Descriptions().ShouldHaveSingleItem();
        description.ShouldStartWith($"install /{DropInScenario.Target} (SHA-256 ", StringComparison.Ordinal);
        description.ShouldEndWith("); reload systemd", StringComparison.Ordinal);
        observation.PlannedChanges[0].Privilege.ShouldBe(ChangePrivilege.Elevated);
        host.System.Commands.ShouldBeEmpty();
        host.System.Read(DropInScenario.Target).ShouldBeNull();
    }

    [LinuxFact]
    public async Task An_installed_file_that_systemd_did_not_read_is_only_reloaded()
    {
        // Arrange
        using DropInScenario host = new();
        host.System.Write(DropInScenario.Target, DropInScenario.Content);
        host.Unit = DropInScenario.State(reload: "yes");
        host.System.Changed = _ => host.Unit = DropInScenario.State();

        // Act
        var report = await StepRun.Apply(host.Step());

        // Assert
        report.IsComplete.ShouldBeTrue(report.Failure());
        report.Steps[0].Observed.Descriptions().ShouldBe(["reload systemd"]);
        host.System.Commands.ShouldBe(["systemctl daemon-reload"]);
    }

    [LinuxFact]
    public async Task A_unit_that_no_longer_loads_restores_the_previous_file()
    {
        // Arrange
        using DropInScenario host = new();
        var before = DropInScenario.Content.Replace("50%%", "25%%", StringComparison.Ordinal);
        host.System.Write(DropInScenario.Target, before);
        host.System.Changed = _ => host.Unit = DropInScenario.State(load: "bad-setting");

        // Act
        var report = await StepRun.Apply(host.Step());

        // Assert
        report.Failure().ShouldBe("error: systemd reports tmp.mount as bad-setting, not as loaded. The previous files were restored.");
        host.System.Read(DropInScenario.Target).ShouldBe(before);
        host.System.Commands[^1].ShouldBe("systemctl daemon-reload");
    }

    [LinuxFact]
    public async Task A_file_of_another_program_blocks_the_step()
    {
        // Arrange
        using DropInScenario host = new();
        host.System.Write(DropInScenario.Target, "[Mount]\n");

        // Act
        var report = await StepRun.Apply(host.Step());

        // Assert
        report.Steps[0].Observed.Reason.ShouldBe($"Another program wrote /{DropInScenario.Target}. Move it away first.");
        host.System.Commands.ShouldBeEmpty();
    }

    [LinuxFact]
    public async Task A_link_and_a_directory_that_others_can_change_block_the_step()
    {
        // Arrange
        using DropInScenario linked = new();
        linked.System.Write("etc/other", DropInScenario.Content).Write(DropInScenario.Target + ".other", string.Empty);
        File.CreateSymbolicLink(linked.System.PathOf(DropInScenario.Target), linked.System.PathOf("etc/other"));
        using DropInScenario open = new();
        open.System.Write(DropInScenario.Target, DropInScenario.Content);
        File.SetUnixFileMode(open.System.PathOf("etc/systemd/system/tmp.mount.d"), HomeFileModes.OwnerOnlyDirectory | UnixFileMode.GroupWrite);

        // Act
        var link = await StepRun.Apply(linked.Step());
        var directory = await StepRun.Apply(open.Step());

        // Assert
        link.Steps[0].Observed.Kind.ShouldBe(ObservationKind.Blocked);
        directory.Steps[0].Observed.Reason.ShouldContain("/etc/systemd/system/tmp.mount.d must be a directory of root", StringComparison.Ordinal);
        linked.System.Commands.ShouldBeEmpty();
        open.System.Commands.ShouldBeEmpty();
    }

    [LinuxFact]
    public async Task A_file_of_another_owner_blocks_the_step()
    {
        // Arrange
        using DropInScenario host = new();
        host.System.Write(DropInScenario.Target, DropInScenario.Content);
        host.System.Ownership = new ProcessOutput(0, "1000:1000\n");

        // Act
        var observation = await StepRun.Plan(host.Step());

        // Assert
        observation.Reason.ShouldStartWith($"/{DropInScenario.Target} must belong to root and its group", StringComparison.Ordinal);
    }

    [LinuxTheory]
    [InlineData("not-found", "tmpfs", "systemd reports tmp.mount as not-found, not as loaded.")]
    [InlineData("masked", "tmpfs", "systemd reports tmp.mount as masked, not as loaded.")]
    [InlineData("loaded", "ext4", "tmp.mount is no mount of a tmpfs, and only the options of one can be set.")]
    public async Task A_unit_that_cannot_take_the_file_blocks_the_step(string load, string type, string expected)
    {
        // Arrange
        using DropInScenario host = new();
        host.Unit = DropInScenario.State(load, type);

        // Act
        var observation = await StepRun.Plan(host.Step());

        // Assert
        observation.Reason.ShouldBe(expected);
    }

    [LinuxFact]
    public async Task A_systemd_that_cannot_be_asked_blocks_the_step()
    {
        // Arrange
        using DropInScenario host = new();
        host.Unit = new ProcessOutput(1, string.Empty, "No bus.");

        // Act
        var observation = await StepRun.Plan(host.Step());

        // Assert
        observation.Reason.ShouldBe("systemctl show tmp.mount failed with exit code 1. No bus.");
    }

    [Theory]
    [InlineData("example.service", "Unit", "StartLimitBurst", "5")]
    [InlineData("example.service", "Unit", "StartLimitIntervalSec", "30s")]
    [InlineData("example.service", "Service", "TimeoutStopSec", "infinity")]
    [InlineData("example.service", "Service", "LimitNOFILE", "1024:4096")]
    [InlineData("example@one.service", "Service", "MemoryMax", "2G")]
    [InlineData("example.service", "Service", "MemoryHigh", "80%")]
    [InlineData("example.service", "Service", "MemorySwapMax", "0")]
    [InlineData("example.service", "Service", "CPUQuota", "150%")]
    [InlineData("example.service", "Service", "TasksMax", "4096")]
    [InlineData("example.service", "Service", "IOWeight", "10000")]
    [InlineData("example.timer", "Timer", "Persistent", "true")]
    [InlineData("example.timer", "Timer", "RandomizedDelaySec", "15min")]
    [InlineData("tmp.mount", "Mount", "TimeoutSec", "90s")]
    [InlineData("tmp.mount", "Mount", "Options", "nosuid,nodev,noexec,mode=0755,size=4G,nr_inodes=1m,x-systemd.graceful-option=usrquota")]
    public void A_limit_is_accepted(string unit, string section, string key, string value)
    {
        // Act
        var step = IdleStep.DropIn(unit, "50-example.conf", section, key, value);

        // Assert
        step.Name.ShouldBe("systemd-dropins");
    }

    [Theory]
    [InlineData("Service", "ExecStart", "/usr/bin/example")]
    [InlineData("Service", "ExecStartPre", "/usr/bin/example")]
    [InlineData("Service", "Environment", "LD_PRELOAD=/tmp/a")]
    [InlineData("Service", "EnvironmentFile", "/tmp/a")]
    [InlineData("Service", "User", "root")]
    [InlineData("Service", "RootDirectory", "/tmp")]
    [InlineData("Service", "timeoutstopsec", "5s")]
    [InlineData("Unit", "OnFailure", "example.service")]
    [InlineData("Unit", "Wants", "example.service")]
    [InlineData("Install", "WantedBy", "multi-user.target")]
    [InlineData("Slice", "MemoryMax", "1G")]
    public void A_key_that_is_not_a_limit_of_the_unit_is_refused(string section, string key, string value)
    {
        // Arrange
        Action create = () => _ = IdleStep.DropIn("example.service", "50-example.conf", section, key, value);

        // Act
        var exception = create.ShouldThrow<ArgumentException>();

        // Assert
        exception.Message.ShouldStartWith($"files[0].settings.{section}", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("MemoryMax", "0")]
    [InlineData("MemoryMax", "")]
    [InlineData("MemoryMax", "1G\nExecStart=/tmp/a")]
    [InlineData("MemoryMax", "1G\n")]
    [InlineData("MemoryMax", "1G \\")]
    [InlineData("MemoryMax", "101%")]
    [InlineData("CPUQuota", "%h")]
    [InlineData("CPUWeight", "10001")]
    [InlineData("CPUWeight", "0")]
    [InlineData("LimitNOFILE", "1:2:3")]
    [InlineData("TimeoutStopSec", "soon")]
    [InlineData("MemoryMax", null)]
    public void A_value_of_another_form_is_refused(string key, string? value)
    {
        // Arrange
        Action create = () => _ = IdleStep.DropIn("example.service", "50-example.conf", "Service", key, value!);

        // Act
        var exception = create.ShouldThrow<ArgumentException>();

        // Assert
        exception.Message.ShouldStartWith($"files[0].settings.Service.{key} has a value that is not accepted.", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("nosuid")]
    [InlineData("nodev")]
    [InlineData("nosuid,nodev,suid")]
    [InlineData("nosuid,nodev,dev")]
    [InlineData("nosuid,nodev,exec")]
    [InlineData("nosuid,nodev,bind")]
    [InlineData("nosuid,nodev,mode=0777")]
    [InlineData("nosuid,nodev,mode=0775")]
    [InlineData("nosuid,nodev,mode=4755")]
    [InlineData("nosuid,nodev,size=%h")]
    [InlineData("nosuid,nodev,size=0")]
    [InlineData("nosuid,nodev,uid=1000")]
    [InlineData("nosuid,nodev,x-systemd.makefs")]
    [InlineData("nosuid,nodev,")]
    public void Options_that_weaken_a_mount_are_refused(string options)
    {
        // Arrange
        Action create = () => _ = IdleStep.DropIn("tmp.mount", "50-example.conf", "Mount", "Options", options);

        // Act
        var exception = create.ShouldThrow<ArgumentException>();

        // Assert
        exception.Message.ShouldStartWith("files[0].settings.Mount.Options has a value that is not accepted.", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("example")]
    [InlineData("service")]
    [InlineData(".service")]
    [InlineData("..service")]
    [InlineData("example-.service")]
    [InlineData("example@.service")]
    [InlineData("-example.service")]
    [InlineData("*.service")]
    [InlineData("a/b.service")]
    [InlineData("example.socket")]
    [InlineData("example.path")]
    public void A_unit_that_is_not_one_exact_unit_is_refused(string unit)
    {
        // Arrange
        Action create = () => _ = IdleStep.DropIn(unit, "50-example.conf", "Unit", "StartLimitBurst", "5");

        // Act
        var exception = create.ShouldThrow<ArgumentException>();

        // Assert
        exception.Message.ShouldStartWith("files[0].unit must be the exact name of a mount, service, slice, or timer.", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("50-example")]
    [InlineData(".conf")]
    [InlineData(".hidden.conf")]
    [InlineData("../50-example.conf")]
    [InlineData("-a.conf")]
    [InlineData("a b.conf")]
    public void A_file_name_that_systemd_does_not_read_or_that_leaves_the_directory_is_refused(string name)
    {
        // Arrange
        Action create = () => _ = IdleStep.DropIn("example.service", name, "Service", "MemoryMax", "1G");

        // Act
        var exception = create.ShouldThrow<ArgumentException>();

        // Assert
        exception.Message.ShouldStartWith("files[0].name must be a file name of ASCII letters, digits, and _.- that ends with .conf.", StringComparison.Ordinal);
    }

    [Fact]
    public void A_file_without_settings_no_file_and_a_repeated_file_are_refused()
    {
        // Arrange
        SystemdDropInEntry entry = new("a.service", "a.conf", IdleStep.Settings("Service", "MemoryMax", "1G"));
        Action empty = static () => _ = IdleStep.Of(new SystemdDropInsDeclaration([]));
        Action missing = static () => _ = IdleStep.Of(new SystemdDropInsDeclaration([null!]));
        Action repeated = () => _ = IdleStep.Of(new SystemdDropInsDeclaration([entry, entry]));
        Action bare = static () => _ = IdleStep.Of(new SystemdDropInsDeclaration([new SystemdDropInEntry("a.service", "a.conf", new Dictionary<string, IReadOnlyDictionary<string, string>>())]));
        Action hollow = static () => _ = IdleStep.Of(
            new SystemdDropInsDeclaration([new SystemdDropInEntry("a.service", "a.conf", new Dictionary<string, IReadOnlyDictionary<string, string>> { ["Service"] = null! })]));

        // Act
        string[] messages =
        [
            empty.ShouldThrow<ArgumentException>().Message,
            missing.ShouldThrow<ArgumentException>().Message,
            repeated.ShouldThrow<ArgumentException>().Message,
            bare.ShouldThrow<ArgumentException>().Message,
            hollow.ShouldThrow<ArgumentException>().Message,
        ];

        // Assert
        messages[0].ShouldStartWith("files must have at least one entry.", StringComparison.Ordinal);
        messages[1].ShouldStartWith("files[0].unit is missing.", StringComparison.Ordinal);
        messages[2].ShouldStartWith("files names /etc/systemd/system/a.service.d/a.conf more than once.", StringComparison.Ordinal);
        messages[3].ShouldStartWith("files[0].settings must have at least one key in each section.", StringComparison.Ordinal);
        messages[4].ShouldStartWith("files[0].settings must have at least one key in each section.", StringComparison.Ordinal);
    }
}
