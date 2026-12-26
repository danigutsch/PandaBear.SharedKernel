using System.Runtime.Versioning;

namespace SharedKernel.Workstation.Tests.Unit;

/// <summary>Tests how <see cref="WslConfStep"/> sets keys and keeps the rest of <c>wsl.conf</c>.</summary>
[Trait(TestTraitNames.CapabilityName, "Wsl")]
[SupportedOSPlatform("linux")]
public sealed class WslConfTests
{
    [Theory]
    [InlineData("", "[boot]\nsystemd=true\n")]
    [InlineData("[user]\ndefault=example", "[user]\ndefault=example\n[boot]\nsystemd=true\n")]
    [InlineData("[boot] ; note\r\ncommand=start\r\n[user]\r\ndefault=example\r\n", "[boot] ; note\r\nsystemd=true\r\ncommand=start\r\n[user]\r\ndefault=example\r\n")]
    [InlineData("[boot]\nsystemd = false ; old\n", "[boot]\nsystemd =true ; old\n")]
    [InlineData("[Boot]\nSystemd = True # note\n", "[Boot]\nSystemd = True # note\n")]
    [InlineData("[boot]\nsystemd=false\n", "[boot]\nsystemd=true\n")]
    [InlineData("[user]\nsystemd=false\n[boot]\nsystemd=true\n", "[user]\nsystemd=false\n[boot]\nsystemd=true\n")]
    public void Only_the_named_key_of_the_section_changes(string text, string expected)
    {
        // Act
        var result = WslConfText.Set(text, "boot", "systemd", "true");

        // Assert
        result.ShouldBe(expected);
        WslConfText.Set(result, "boot", "systemd", "true").ShouldBe(expected);
    }

    [Theory]
    [InlineData("[boot]\nsystemd=false\nSystemd=true\n", "/etc/wsl.conf has the key systemd of [boot] more than once. Remove one of them first.")]
    [InlineData("[boot]\n[boot] # again\n", "/etc/wsl.conf has the section [boot] more than once. Remove one of them first.")]
    public void A_section_or_a_key_that_is_there_twice_is_refused(string text, string message)
    {
        // Arrange
        Action set = () => _ = WslConfText.Set(text, "boot", "systemd", "true");

        // Act
        var exception = set.ShouldThrow<InvalidOperationException>();

        // Assert
        exception.Message.ShouldBe(message);
    }

    [LinuxFact]
    public async Task The_first_change_keeps_the_present_file_and_a_later_one_keeps_the_first_copy()
    {
        // Arrange
        using SystemScenario system = new();
        system.Write("etc/wsl.conf", "[user]\ndefault=example\n");

        // Act
        var first = await StepRun.Apply(system.Conf(("boot", "systemd", "true")));
        var second = await StepRun.Apply(system.Conf(("boot", "systemd", "true"), ("interop", "enabled", "false")));

        // Assert
        first.IsComplete.ShouldBeTrue(first.Failure());
        second.IsComplete.ShouldBeTrue(second.Failure());
        system.Read("etc/wsl.conf").ShouldBe("[user]\ndefault=example\n[boot]\nsystemd=true\n[interop]\nenabled=false\n");
        system.Read("etc/wsl.conf.before-workstation").ShouldBe("[user]\ndefault=example\n");
        system.Commands.ShouldBe(["install 0600 /etc/wsl.conf.before-workstation", "install 0644 /etc/wsl.conf", "install 0644 /etc/wsl.conf"]);
    }

    [LinuxFact]
    public async Task A_plan_names_the_keys_and_the_restart_and_changes_nothing()
    {
        // Arrange
        using SystemScenario system = new();

        // Act
        var observation = await StepRun.Plan(system.Conf(("boot", "systemd", "true")));

        // Assert
        var plan = observation.Descriptions().ShouldHaveSingleItem();
        plan.ShouldStartWith("set boot.systemd=true: install /etc/wsl.conf (SHA-256 ", StringComparison.Ordinal);
        plan.ShouldEndWith("; restart the distribution to use it", StringComparison.Ordinal);
        system.Commands.ShouldBeEmpty();
    }

    [LinuxFact]
    public async Task A_file_that_others_can_write_is_installed_again()
    {
        // Arrange
        using SystemScenario system = new();
        system.Write("etc/wsl.conf", "[boot]\nsystemd=true\n");
        File.SetUnixFileMode(system.PathOf("etc/wsl.conf"), SystemScenario.Readable | UnixFileMode.OtherWrite);

        // Act
        var report = await StepRun.Apply(system.Conf(("boot", "systemd", "true")));

        // Assert
        report.IsComplete.ShouldBeTrue(report.Failure());
        File.GetUnixFileMode(system.PathOf("etc/wsl.conf")).ShouldBe(SystemScenario.Readable);
    }

    [LinuxFact]
    public async Task A_file_that_cannot_be_installed_restores_the_previous_one()
    {
        // Arrange
        using SystemScenario system = new();
        system.Write("etc/wsl.conf", "[user]\ndefault=example\n");
        system.Fails = command => command == "install 0644 /etc/wsl.conf" && system.Commands.Length == 2;

        // Act
        var report = await StepRun.Apply(system.Conf(("boot", "systemd", "true")));

        // Assert
        report.Failure().ShouldEndWith("The previous files were restored.", StringComparison.Ordinal);
        system.Read("etc/wsl.conf").ShouldBe("[user]\ndefault=example\n");
        system.Read("etc/wsl.conf.before-workstation").ShouldBeNull();
    }

    [LinuxFact]
    public async Task A_link_in_the_place_of_the_file_blocks_the_step()
    {
        // Arrange
        using SystemScenario system = new();
        system.Write("etc/other.conf", string.Empty);
        File.CreateSymbolicLink(system.PathOf("etc/wsl.conf"), system.PathOf("etc/other.conf"));

        // Act
        var observation = await StepRun.Plan(system.Conf(("boot", "systemd", "true")));

        // Assert
        observation.Reason.ShouldBe("There is no regular file with this name, and a symbolic link is not followed.");
    }

    [LinuxFact]
    public async Task Another_linux_host_blocks_the_step()
    {
        // Arrange
        using SystemScenario system = new();
        system.Write("proc/sys/kernel/osrelease", "6.6.0-generic\n");

        // Act
        var observation = await StepRun.Plan(system.Conf(("boot", "systemd", "true")));

        // Assert
        observation.Reason.ShouldBe("This host is not a WSL distribution.");
    }

    [Theory]
    [InlineData("boot", "systemd", "true # note", "conf.boot.systemd must be")]
    [InlineData("boot", "systemd", "true\n[user]", "conf.boot.systemd must be")]
    [InlineData("boot]", "systemd", "true", "conf must have an object for each section")]
    [InlineData("boot", "system d", "true", "conf.boot.system d must be")]
    public void A_name_or_a_value_that_could_become_another_line_is_refused(string section, string key, string value, string message)
    {
        // Arrange
        WslDeclaration declaration = new(new Dictionary<string, IReadOnlyDictionary<string, string>> { [section] = new Dictionary<string, string> { [key] = value } });
        Action create = () => _ = new WslConfStep(declaration, null, ScriptedProcessRunner.InOrder(), ScriptedProcessRunner.InOrder());

        // Act
        var exception = create.ShouldThrow<ArgumentException>();

        // Assert
        exception.Message.ShouldStartWith(message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("boot", "command")]
    [InlineData("Boot", "COMMAND")]
    [InlineData("boot", "unknown")]
    public void A_key_that_can_run_a_program_at_every_start_needs_its_own_permission(string section, string key)
    {
        // Arrange
        Dictionary<string, IReadOnlyDictionary<string, string>> conf = new() { [section] = new Dictionary<string, string> { [key] = "example" } };
        Action create = () => _ = new WslConfStep(new WslDeclaration(conf), null, ScriptedProcessRunner.InOrder(), ScriptedProcessRunner.InOrder());
        WslConfStep allowed = new(new WslDeclaration(conf, allowBootCommand: true), null, ScriptedProcessRunner.InOrder(), ScriptedProcessRunner.InOrder());

        // Act
        var exception = create.ShouldThrow<ArgumentException>();

        // Assert
        exception.Message.ShouldStartWith($"conf.{section}.{key} can run a program as root at every start of the distribution, which needs allowBootCommand.", StringComparison.Ordinal);
        allowed.Name.ShouldBe("wsl-conf");
    }

    [Theory]
    [InlineData("user", "default", "root")]
    [InlineData("User", "Default", "root")]
    [InlineData("user", "default", "\"root\"")]
    [InlineData("user", "default", "'root'")]
    [InlineData("user", "default", "ro\\ot")]
    [InlineData("user", "default", "0")]
    public void Root_as_the_default_user_needs_its_own_permission(string section, string key, string value)
    {
        // Arrange
        Dictionary<string, IReadOnlyDictionary<string, string>> conf = new() { [section] = new Dictionary<string, string> { [key] = value } };
        Action create = () => _ = new WslConfStep(new WslDeclaration(conf, allowBootCommand: true), null, ScriptedProcessRunner.InOrder(), ScriptedProcessRunner.InOrder());
        WslConfStep allowed = new(new WslDeclaration(conf, allowRootUser: true), null, ScriptedProcessRunner.InOrder(), ScriptedProcessRunner.InOrder());

        // Act
        var exception = create.ShouldThrow<ArgumentException>();

        // Assert
        exception.Message.ShouldStartWith($"conf.{section}.{key} makes root the default user of the distribution, which needs allowRootUser.", StringComparison.Ordinal);
        allowed.Name.ShouldBe("wsl-conf");
    }

    [Theory]
    [InlineData("user", "default", "example")]
    [InlineData("user", "default", "rooted")]
    [InlineData("interop", "enabled", "true")]
    [InlineData("automount", "options", "metadata")]
    public void A_key_that_gives_no_root_program_needs_no_permission(string section, string key, string value)
    {
        // Arrange
        Dictionary<string, IReadOnlyDictionary<string, string>> conf = new() { [section] = new Dictionary<string, string> { [key] = value } };

        // Act
        WslConfStep step = new(new WslDeclaration(conf), null, ScriptedProcessRunner.InOrder(), ScriptedProcessRunner.InOrder());

        // Assert
        step.Name.ShouldBe("wsl-conf");
    }

    [LinuxFact]
    public async Task A_directory_of_the_file_that_another_account_can_change_blocks_the_step()
    {
        // Arrange
        using SystemScenario system = new();
        system.Write("etc/wsl.conf", string.Empty);
        File.SetUnixFileMode(system.PathOf("etc"), HomeFileModes.OwnerOnlyDirectory | UnixFileMode.GroupWrite);

        // Act
        var report = await StepRun.Apply(system.Conf(("boot", "systemd", "true")));

        // Assert
        report.Steps[0].Observed.Reason.ShouldBe("/etc must be a directory of root, not a link, and neither its group nor others may write to it.");
        system.Commands.ShouldBeEmpty();
    }

    [LinuxFact]
    public async Task The_plan_shows_a_permitted_command_of_the_start()
    {
        // Arrange
        using SystemScenario system = new();
        WslDeclaration declaration = new(
            new Dictionary<string, IReadOnlyDictionary<string, string>> { ["boot"] = new Dictionary<string, string> { ["command"] = "example --flag" } }, allowBootCommand: true);
        WslConfStep step = new(declaration, system.RuntimeDirectory, system.Observer, system.Privileged) { SystemRoot = system.Root };

        // Act
        var observation = await StepRun.Plan(step);

        // Assert
        observation.Descriptions().ShouldHaveSingleItem().ShouldStartWith("set boot.command=example --flag: install /etc/wsl.conf", StringComparison.Ordinal);
    }

    [LinuxFact]
    public async Task A_present_file_of_another_group_blocks_the_step()
    {
        // Arrange
        using SystemScenario system = new() { Ownership = new ProcessOutput(0, "0:4\n") };
        system.Write("etc/wsl.conf", "[user]\ndefault=example\n");

        // Act
        var observation = await StepRun.Plan(system.Conf(("boot", "systemd", "true")));

        // Assert
        observation.Reason.ShouldContain("/etc/wsl.conf must belong to root and its group", StringComparison.Ordinal);
    }

    [Fact]
    public void Two_names_that_differ_only_in_case_are_refused()
    {
        // Arrange
        WslDeclaration declaration = new(new Dictionary<string, IReadOnlyDictionary<string, string>>
        {
            ["boot"] = new Dictionary<string, string> { ["systemd"] = "true", ["Systemd"] = "false" },
        });
        Action create = () => _ = new WslConfStep(declaration, null, ScriptedProcessRunner.InOrder(), ScriptedProcessRunner.InOrder());

        // Act
        var exception = create.ShouldThrow<ArgumentException>();

        // Assert
        exception.Message.ShouldStartWith("conf names boot.systemd more than once.", StringComparison.Ordinal);
    }

    [Fact]
    public void A_declaration_without_keys_is_refused()
    {
        // Arrange
        Action create = static () => _ = new WslConfStep(new WslDeclaration(), null, ScriptedProcessRunner.InOrder(), ScriptedProcessRunner.InOrder());

        // Act
        var exception = create.ShouldThrow<ArgumentException>();

        // Assert
        exception.Message.ShouldStartWith("conf must have at least one section.", StringComparison.Ordinal);
    }
}
