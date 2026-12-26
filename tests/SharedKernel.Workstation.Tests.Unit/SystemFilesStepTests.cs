using System.Runtime.Versioning;

namespace SharedKernel.Workstation.Tests.Unit;

/// <summary>Tests what <see cref="SystemFilesStep"/> installs as root, and what it keeps or refuses.</summary>
[Trait(TestTraitNames.CapabilityName, "SystemFiles")]
[SupportedOSPlatform("linux")]
public sealed class SystemFilesStepTests
{
    private const string Receipt = "var/lib/sharedkernel-workstation/system-files.accepted";

    private static readonly (string Source, string Target) Policy = ("policy.json", "/etc/example/policy.json");
    private static readonly (string Source, string Target) Greeter = ("greeter", "/etc/dconf/db/example.d/50-greeter");

    [LinuxFact]
    public async Task An_apply_installs_the_files_updates_dconf_and_is_then_satisfied()
    {
        // Arrange
        using SystemScenario system = new();
        system.WithSource("policy.json", "{}\n").WithSource("greeter", "[a]\nb='c'\n").Write("usr/bin/dconf", string.Empty);

        // Act
        var report = await StepRun.Apply(system.Files(true, Policy, Greeter));

        // Assert
        report.IsComplete.ShouldBeTrue(report.Failure());
        system.Read("etc/example/policy.json").ShouldBe("{}\n");
        system.Commands.ShouldBe(
            ["install 0644 /etc/example/policy.json", "install 0644 /etc/dconf/db/example.d/50-greeter", "dconf update", $"install 0644 /{Receipt}"]);
    }

    [LinuxFact]
    public async Task A_file_of_another_program_is_kept_and_a_file_of_the_step_is_replaced()
    {
        // Arrange
        using SystemScenario system = new();
        system.Write("etc/example/policy.json", "other\n").WithSource("policy.json", "first\n");
        var first = await StepRun.Apply(system.Files(false, Policy));
        system.WithSource("policy.json", "second\n");

        // Act
        var second = await StepRun.Apply(system.Files(false, Policy));

        // Assert
        first.IsComplete.ShouldBeTrue(first.Failure());
        second.IsComplete.ShouldBeTrue(second.Failure());
        system.Read("etc/example/policy.json").ShouldBe("second\n");
        system.Read("etc/example/policy.json.before-workstation").ShouldBe("other\n");
        File.GetUnixFileMode(system.PathOf("etc/example/policy.json.before-workstation")).ShouldBe(HomeFileModes.OwnerOnly);
    }

    [LinuxFact]
    public async Task A_second_foreign_file_blocks_the_step_and_both_stay()
    {
        // Arrange
        using SystemScenario system = new();
        system.Write("etc/example/policy.json", "other\n").Write("etc/example/policy.json.before-workstation", "older\n").WithSource("policy.json", "mine\n");

        // Act
        var report = await StepRun.Apply(system.Files(false, Policy));

        // Assert
        report.Steps[0].Observed.Reason.ShouldBe(
            "Another program wrote /etc/example/policy.json, and /etc/example/policy.json.before-workstation already exists. Move one of them away.");
        system.Commands.ShouldBeEmpty();
    }

    [LinuxFact]
    public async Task A_failure_of_a_later_file_restores_all_of_them()
    {
        // Arrange
        using SystemScenario system = new();
        system.WithSource("policy.json", "{}\n").WithSource("greeter", "new\n").Write("usr/bin/dconf", string.Empty).Write("etc/dconf/db/example.d/50-greeter", "old\n");
        system.Fails = command => command == "dconf update" && system.Commands.Count(static earlier => earlier == "dconf update") == 1;

        // Act
        var report = await StepRun.Apply(system.Files(true, Policy, Greeter));

        // Assert
        report.Failure().ShouldBe("error: dconf update failed with exit code 1. Refused. The previous files were restored.");
        system.Read("etc/example/policy.json").ShouldBeNull();
        system.Read("etc/dconf/db/example.d/50-greeter").ShouldBe("old\n");
        system.Read("etc/dconf/db/example.d/50-greeter.before-workstation").ShouldBeNull();
        system.Read(Receipt).ShouldBeNull();
        system.Commands[^1].ShouldBe("dconf update");
    }

    [LinuxFact]
    public async Task A_command_above_its_time_limit_restores_the_files_and_says_that_it_may_still_run()
    {
        // Arrange
        using SystemScenario system = new();
        system.WithSource("policy.json", "{}\n");
        ScriptedProcessRunner slow = new(static async (startInfo, _, cancellationToken) =>
        {
            if (startInfo.ArgumentList[^1].EndsWith("policy.json", StringComparison.Ordinal) && startInfo.FileName.EndsWith("install", StringComparison.Ordinal))
            {
                await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
            }

            return new ProcessOutput(0, string.Empty);
        });
        SystemFilesDeclaration declaration = new([new SystemFileEntry(Policy.Source, Policy.Target)], otherTargets: [Policy.Target]);
        SystemFilesStep step = new(declaration, system.Home.Assets, system.RuntimeDirectory, system.Observer, slow)
        {
            SystemRoot = system.Root,
            CommandLimit = TimeSpan.FromMilliseconds(200),
        };

        // Act
        var report = await StepRun.Apply(step);

        // Assert
        report.Failure().ShouldContain("did not finish within 0.2 seconds. That command may still be running. The previous files were restored.", StringComparison.Ordinal);
    }

    [LinuxFact]
    public async Task A_cancellation_after_an_installation_restores_the_files_and_propagates()
    {
        // Arrange
        using CancellationTokenSource source = new();
        using SystemScenario system = new();
        system.WithSource("policy.json", "{}\n").WithSource("greeter", "new\n");
        system.Fails = command =>
        {
            if (command == "install 0644 /etc/example/policy.json")
            {
                source.Cancel();
            }

            return false;
        };
        ConvergenceRun run = new([system.Files(false, Policy, Greeter)]);
        Func<Task> apply = async () => await run.Run(apply: true, static (_, _) => true, source.Token);

        // Act
        await apply.ShouldThrowAssignableTo<OperationCanceledException>();

        // Assert
        system.Read("etc/example/policy.json").ShouldBeNull();
        system.Commands.ShouldBe(
            ["install 0644 /etc/example/policy.json", "rm -f -- /etc/example/policy.json", "rm -f -- /etc/dconf/db/example.d/50-greeter"]);
    }

    [LinuxFact]
    public async Task A_file_that_changed_after_the_plan_is_kept()
    {
        // Arrange
        using SystemScenario system = new();
        system.WithSource("policy.json", "{}\n");
        InterferingStep step = new(system.Files(false, Policy), () => system.Write("etc/example/policy.json", "other\n"));

        // Act
        var report = await StepRun.Apply(step);

        // Assert
        report.Failure().ShouldBe("error: /etc/example/policy.json changed after it was read, and was kept. Run the command again.");
        system.Read("etc/example/policy.json").ShouldBe("other\n");
        system.Commands.ShouldBeEmpty();
    }

    [LinuxTheory]
    [InlineData("writable", "Root installs policy.json, so policy.json must belong to the running account or root")]
    [InlineData("writable-root", "Root installs policy.json, so the root of the repository must belong")]
    [InlineData("large", "policy.json is larger than 64 KiB.")]
    [InlineData("empty", "policy.json is empty.")]
    [InlineData("link", "")]
    public async Task A_source_that_root_must_not_install_blocks_the_step(string kind, string reason)
    {
        // Arrange
        using SystemScenario system = new();
        system.WithSource("policy.json", kind switch { "large" => new string('a', (64 * 1024) + 1), "empty" => string.Empty, _ => "{}\n" });
        var source = Path.Join(system.Home.Assets, "policy.json");
        switch (kind)
        {
            case "writable":
                File.SetUnixFileMode(source, HomeFileModes.OwnerOnly | UnixFileMode.GroupWrite);
                break;
            case "writable-root":
                File.SetUnixFileMode(system.Home.Assets, HomeFileModes.OwnerOnlyDirectory | UnixFileMode.OtherWrite);
                break;
            case "link":
                File.Move(source, source + ".other");
                File.CreateSymbolicLink(source, source + ".other");
                break;
        }

        // Act
        var report = await StepRun.Apply(system.Files(false, Policy));

        // Assert
        report.IsBlocked.ShouldBeTrue();
        report.Steps[0].Observed.Reason.ShouldContain(reason, StringComparison.Ordinal);
        system.Commands.ShouldBeEmpty();
    }

    [LinuxTheory]
    [InlineData(null)]
    [InlineData("open")]
    public async Task Without_a_private_runtime_directory_the_step_is_blocked(string? kind)
    {
        // Arrange
        using SystemScenario system = new();
        system.WithSource("policy.json", "{}\n");
        File.SetUnixFileMode(system.RuntimeDirectory!, HomeFileModes.OwnerOnlyDirectory | UnixFileMode.OtherExecute);
        system.RuntimeDirectory = kind is null ? null : system.RuntimeDirectory;

        // Act
        var observation = await StepRun.Plan(system.Files(false, Policy));

        // Assert
        observation.Reason.ShouldStartWith("XDG_RUNTIME_DIR must", StringComparison.Ordinal);
    }

    [LinuxFact]
    public async Task Dconf_that_is_not_installed_blocks_the_step()
    {
        // Arrange
        using SystemScenario system = new();
        system.WithSource("greeter", "new\n");

        // Act
        var observation = await StepRun.Plan(system.Files(true, Greeter));

        // Assert
        observation.Reason.ShouldBe("/usr/bin/dconf is not installed, and updateDconf needs it.");
    }

    [LinuxTheory]
    [InlineData("0:4\n", 0, "/etc/example/policy.json must belong to root and its group")]
    [InlineData("1000:0\n", 0, "/etc/example/policy.json must belong to root and its group")]
    [InlineData("", 1, "stat /etc/example/policy.json failed with exit code 1.")]
    public async Task A_present_file_whose_owner_or_group_a_restore_would_lose_blocks_the_step(string ownership, int exitCode, string reason)
    {
        // Arrange
        using SystemScenario system = new() { Ownership = new ProcessOutput(exitCode, ownership) };
        system.Write("etc/example/policy.json", "other\n").WithSource("policy.json", "{}\n");

        // Act
        var report = await StepRun.Apply(system.Files(false, Policy));

        // Assert
        report.Steps[0].Observed.Reason!.ShouldContain(reason, StringComparison.Ordinal);
        system.Commands.ShouldBeEmpty();
    }

    [LinuxTheory]
    [InlineData("writable")]
    [InlineData("link")]
    [InlineData("file")]
    public async Task A_target_whose_directory_another_account_can_change_blocks_the_step(string kind)
    {
        // Arrange
        using SystemScenario system = new();
        system.WithSource("policy.json", "{}\n").Write("etc/other/present", string.Empty);
        switch (kind)
        {
            case "writable":
                system.Write("etc/example/present", string.Empty);
                File.SetUnixFileMode(system.PathOf("etc/example"), HomeFileModes.OwnerOnlyDirectory | UnixFileMode.GroupWrite);
                break;
            case "link":
                Directory.CreateSymbolicLink(system.PathOf("etc/example"), system.PathOf("etc/other"));
                break;
            default:
                system.Write("etc/example", string.Empty);
                break;
        }

        // Act
        var report = await StepRun.Apply(system.Files(false, Policy));

        // Assert
        report.Steps[0].Observed.Reason.ShouldBe("/etc/example must be a directory of root, not a link, and neither its group nor others may write to it.");
        system.Commands.ShouldBeEmpty();
    }

    [LinuxTheory]
    [InlineData("var/lib")]
    [InlineData("var/lib/sharedkernel-workstation")]
    public async Task A_directory_of_the_receipt_that_another_account_can_change_blocks_the_step(string directory)
    {
        // Arrange
        using SystemScenario system = new();
        system.WithSource("policy.json", "{}\n").Write(Receipt, string.Empty);
        File.SetUnixFileMode(system.PathOf(directory), HomeFileModes.OwnerOnlyDirectory | UnixFileMode.GroupWrite);

        // Act
        var report = await StepRun.Apply(system.Files(false, Policy));

        // Assert
        report.Steps[0].Observed.Reason.ShouldBe($"/{directory} must be a directory of root, not a link, and neither its group nor others may write to it.");
        system.Commands.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("/etc/sudoers")]
    [InlineData("/etc/sudoers.d/example")]
    [InlineData("/etc/passwd")]
    [InlineData("/etc/passwd-")]
    [InlineData("/etc/shadow")]
    [InlineData("/etc/group")]
    [InlineData("/etc/gshadow")]
    [InlineData("/etc/pam.d/example")]
    [InlineData("/etc/crontab")]
    [InlineData("/etc/cron.d/example")]
    [InlineData("/etc/cron.daily/example")]
    [InlineData("/etc/anacrontab")]
    [InlineData("/etc/pam.conf")]
    [InlineData("/etc/polkit-1/rules.d/example.rules")]
    [InlineData("/etc/udev/rules.d/example.rules")]
    [InlineData("/etc/init.d/example")]
    [InlineData("/etc/rc.local")]
    [InlineData("/etc/modprobe.d/example.conf")]
    [InlineData("/etc/systemd/system/example.service")]
    [InlineData("/etc/systemd/journald.conf.d/example.conf")]
    [InlineData("/etc/ssh/sshd_config.d/example.conf")]
    [InlineData("/etc/ufw/user.rules")]
    [InlineData("/etc/default/ufw")]
    [InlineData("/etc/wsl.conf")]
    [InlineData("/etc/ld.so.preload")]
    [InlineData("/etc/ld.so.conf")]
    [InlineData("/etc/ld.so.conf.d/example.conf")]
    [InlineData("/etc/profile")]
    [InlineData("/etc/profile.d/example.sh")]
    [InlineData("/etc/environment")]
    [InlineData("/etc/environment.d/example.conf")]
    public void A_target_that_gives_root_or_that_another_step_guards_is_refused(string target)
    {
        // Arrange
        SystemFilesDeclaration declaration = new([new SystemFileEntry("a", target)], otherTargets: [target]);
        Action create = () => _ = new SystemFilesStep(declaration, "/repository", null, ScriptedProcessRunner.InOrder(), ScriptedProcessRunner.InOrder());

        // Act
        var exception = create.ShouldThrow<ArgumentException>();

        // Assert
        exception.Message.ShouldStartWith($"files[0].target must not be {target}, which can give root access or belongs to another command.", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("/etc/dconf/profile/example")]
    [InlineData("/etc/dconf/db/example.d/50-greeter")]
    [InlineData("/etc/example/sudoers")]
    [InlineData("/etc/Shadow")]
    public void A_target_that_only_resembles_a_guarded_place_is_accepted(string target)
    {
        // Arrange
        SystemFilesDeclaration declaration = new([new SystemFileEntry("a", target)], otherTargets: [target]);

        // Act
        SystemFilesStep step = new(declaration, "/repository", null, ScriptedProcessRunner.InOrder(), ScriptedProcessRunner.InOrder());

        // Assert
        step.Name.ShouldBe("system-files");
    }

    [Theory]
    [InlineData("/etc/dconf/db/example.d/50-greeter")]
    [InlineData("/etc/dconf/db/example.d/locks/50-greeter")]
    [InlineData("/etc/dconf/profile/example")]
    public void A_target_of_dconf_needs_no_permission(string target)
    {
        // Arrange
        SystemFilesDeclaration declaration = new([new SystemFileEntry("a", target)]);

        // Act
        SystemFilesStep step = new(declaration, "/repository", null, ScriptedProcessRunner.InOrder(), ScriptedProcessRunner.InOrder());

        // Assert
        step.Name.ShouldBe("system-files");
    }

    [Theory]
    [InlineData("/etc/dconf/db/example")]
    [InlineData("/etc/dconf/db/example/50-greeter")]
    [InlineData("/etc/dconf/db/.d/50-greeter")]
    [InlineData("/etc/dconf/db/example.d/locks")]
    [InlineData("/etc/dconf/db/example.d/other/50-greeter")]
    [InlineData("/etc/dconf/db/example.d/locks/other/50-greeter")]
    [InlineData("/etc/dconf/profile/example/other")]
    [InlineData("/etc/dconf/other/example")]
    [InlineData("/etc/Dconf/profile/example")]
    [InlineData("/etc/example/policy.json")]
    public void Another_target_must_be_named_exactly(string target)
    {
        // Arrange
        SystemFileEntry[] files = [new("a", target)];
        Action create = () => _ = new SystemFilesStep(new SystemFilesDeclaration(files), "/repository", null, ScriptedProcessRunner.InOrder(), ScriptedProcessRunner.InOrder());

        // Act
        var exception = create.ShouldThrow<ArgumentException>();
        SystemFilesStep permitted = new(
            new SystemFilesDeclaration(files, otherTargets: [target]), "/repository", null, ScriptedProcessRunner.InOrder(), ScriptedProcessRunner.InOrder());

        // Assert
        exception.Message.ShouldStartWith($"files[0].target {target} is not a keyfile, a lock, or a profile of dconf, so otherTargets must name it exactly.", StringComparison.Ordinal);
        permitted.Name.ShouldBe("system-files");
    }

    [Theory]
    [InlineData("policy.json", "/etc//sudoers", "files[0].target must be an absolute path below /etc.")]
    [InlineData("policy.json", "/etc/./sudoers", "files[0].target must be an absolute path below /etc.")]
    [InlineData("../policy.json", "/etc/example", "files[0].source must be")]
    [InlineData("policy.json", "/usr/bin/example", "files[0].target must be an absolute path below /etc.")]
    [InlineData("policy.json", "/etc/../usr/bin/example", "files[0].target must be an absolute path below /etc.")]
    public void A_path_that_leaves_its_directory_is_refused(string source, string target, string message)
    {
        // Arrange
        SystemFilesDeclaration declaration = new([new SystemFileEntry(source, target)]);
        Action create = () => _ = new SystemFilesStep(declaration, "/repository", null, ScriptedProcessRunner.InOrder(), ScriptedProcessRunner.InOrder());

        // Act
        var exception = create.ShouldThrow<ArgumentException>();

        // Assert
        exception.Message.ShouldStartWith(message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(0, "files must name at least one file.")]
    [InlineData(2, "files names /etc/example more than once.")]
    public void No_file_and_a_repeated_target_are_refused(int count, string message)
    {
        // Arrange
        SystemFilesDeclaration declaration = new([.. Enumerable.Repeat(new SystemFileEntry("a", "/etc/example"), count)], otherTargets: ["/etc/example"]);
        Action create = () => _ = new SystemFilesStep(declaration, "/repository", null, ScriptedProcessRunner.InOrder(), ScriptedProcessRunner.InOrder());

        // Act
        var exception = create.ShouldThrow<ArgumentException>();

        // Assert
        exception.Message.ShouldStartWith(message, StringComparison.Ordinal);
    }
}
