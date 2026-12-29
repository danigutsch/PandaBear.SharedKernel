using System.Runtime.Versioning;

namespace SharedKernel.Workstation.Tests.Unit;

/// <summary>Tests how <see cref="AccountStep"/> changes the login shell and the groups, and which it refuses.</summary>
[Trait(TestTraitNames.CapabilityName, "Account")]
[SupportedOSPlatform("linux")]
public sealed class AccountStepTests
{
    private const string Shell = "/usr/bin/example-shell";

    [LinuxFact]
    public async Task A_plan_names_each_change_and_an_apply_makes_only_these()
    {
        // Arrange
        using AccountScenario host = new();
        var step = host.Step(Shell, ["render", "docker"], ["docker"]);

        // Act
        var plan = await StepRun.Plan(step);
        var planned = host.System.Commands;
        var report = await StepRun.Apply(step);

        // Assert
        plan.Descriptions().ShouldBe(
        [
            "set the login shell of example from /bin/bash to /usr/bin/example-shell",
            "add example to the group render",
            "add example to the group docker, which can start a container that mounts the whole file system as root",
        ]);
        plan.PlannedChanges.All(static change => change.Privilege == ChangePrivilege.Elevated).ShouldBeTrue();
        planned.ShouldBeEmpty();
        report.IsComplete.ShouldBeTrue(report.Failure());
        host.System.Commands.ShouldBe(["usermod -s /usr/bin/example-shell example", "usermod -aG render example", "usermod -aG docker example"]);
        host.System.Privileged.Runs.All(static run => run.FileName == "/usr/sbin/usermod").ShouldBeTrue();
        await StepRun.ShouldBeSatisfied(step);
    }

    [LinuxFact]
    public async Task A_shell_and_a_group_that_the_account_has_need_no_change()
    {
        // Arrange
        using AccountScenario host = new() { Shell = Shell };
        host.Groups["own"] = "1000";

        // Act
        var report = await StepRun.Apply(host.Step(Shell, ["own"], ["own"]));

        // Assert
        report.IsComplete.ShouldBeTrue(report.Failure());
        host.System.Commands.ShouldBeEmpty();
    }

    [LinuxTheory]
    [InlineData("/usr/bin/unlisted-shell", "/etc/shells does not list /usr/bin/unlisted-shell.")]
    [InlineData("/usr/bin/absent-shell", "/usr/bin/absent-shell is not a program that every account can run.")]
    [InlineData("/usr/bin/flat-shell", "/usr/bin/flat-shell is not a program that every account can run.")]
    public async Task A_shell_that_could_lock_the_account_out_blocks_the_step(string shell, string expected)
    {
        // Arrange
        using AccountScenario host = new();

        // Act
        var report = await StepRun.Apply(host.Step(shell, ["render"]));

        // Assert
        report.Steps[0].Observed.Reason.ShouldBe(expected);
        host.System.Commands.ShouldBeEmpty();
    }

    [LinuxFact]
    public async Task A_list_of_shells_that_another_account_can_change_blocks_the_step()
    {
        // Arrange
        using AccountScenario host = new();
        File.SetUnixFileMode(host.System.PathOf("etc/shells"), SystemScenario.Readable | UnixFileMode.OtherWrite);
        using AccountScenario linked = new();
        File.Move(linked.System.PathOf("etc/shells"), linked.System.PathOf("etc/other"));
        File.CreateSymbolicLink(linked.System.PathOf("etc/shells"), linked.System.PathOf("etc/other"));

        // Act
        var open = await StepRun.Plan(host.Step(Shell));
        var link = await StepRun.Plan(linked.Step(Shell));

        // Assert
        open.Reason.ShouldBe("/etc/shells must be a regular file of root that neither its group nor others can write to.");
        link.Reason.ShouldBe("/etc/shells must be a regular file of root that neither its group nor others can write to.");
    }

    [LinuxTheory]
    [InlineData("missing", "The group missing does not exist.")]
    [InlineData("alias", "The group alias has the number 0, so it is the group of root under another name.")]
    public async Task A_group_that_is_missing_or_an_alias_of_root_blocks_the_step(string group, string expected)
    {
        // Arrange
        using AccountScenario host = new();

        // Act
        var report = await StepRun.Apply(host.Step(groups: ["render", group], acknowledged: [group]));

        // Assert
        report.Steps[0].Observed.Reason.ShouldBe(expected);
        host.System.Commands.ShouldBeEmpty();
    }

    [LinuxTheory]
    [InlineData("0\n", null, "This step must run as the account that it changes, not as root.")]
    [InlineData("1000\n", "other:x:1001:1000::/home/other:/bin/bash\n", "getent does not report the account 1000.")]
    [InlineData("1000\n", "example\n", "getent does not report the account 1000.")]
    [InlineData("1000\n", "-o:x:1000:1000::/home/example:/bin/bash\n", "getent does not report the account 1000.")]
    [InlineData("example\n", null, "id does not report the number of the account.")]
    public async Task An_account_that_is_root_or_not_certain_blocks_the_step(string userId, string? row, string expected)
    {
        // Arrange
        using AccountScenario host = new() { UserId = userId, Row = row };

        // Act
        var observation = await StepRun.Plan(host.Step(Shell));

        // Assert
        observation.Reason.ShouldBe(expected);
    }

    [LinuxTheory]
    [InlineData("Example", "Example,,,,umask=022")]
    [InlineData("", ",,,,umask=022")]
    [InlineData("Example,1,2,3", "Example,1,2,3,umask=022")]
    [InlineData("Example,1,2,3,other", "Example,1,2,3,other,umask=022")]
    [InlineData("Example,,,,umask=002,nice=5", "Example,,,,nice=5,umask=022")]
    [InlineData("Example,,,,umask=022,umask=002", "Example,,,,umask=022")]
    public async Task A_umask_joins_the_comment_of_the_account_and_keeps_its_other_fields(string present, string expected)
    {
        // Arrange
        using AccountScenario host = new() { Comment = present };
        var step = host.Step(umask: "022");

        // Act
        var plan = await StepRun.Plan(step);
        var report = await StepRun.Apply(step);

        // Assert
        plan.Descriptions().ShouldBe(["set the umask of example to 022 from its next login on"]);
        report.IsComplete.ShouldBeTrue(report.Failure());
        host.System.Commands.ShouldBe([$"usermod -c {expected} example"]);
        await StepRun.ShouldBeSatisfied(step);
    }

    [Theory]
    [InlineData("")]
    [InlineData("22")]
    [InlineData("0022")]
    [InlineData("002")]
    [InlineData("020")]
    [InlineData("122")]
    [InlineData("028")]
    [InlineData("022,pri=1")]
    public void A_umask_that_lets_others_write_or_is_no_mask_is_refused(string umask)
    {
        // Arrange
        Action create = () => _ = IdleStep.Of(new AccountDeclaration(umask: umask));

        // Act
        var exception = create.ShouldThrow<ArgumentException>();

        // Assert
        exception.Message.ShouldStartWith("umask must be three octal digits", StringComparison.Ordinal);
    }

    [LinuxFact]
    public async Task A_failure_of_usermod_is_reported()
    {
        // Arrange
        using AccountScenario host = new();
        host.System.Fails = static _ => true;

        // Act
        var report = await StepRun.Apply(host.Step(groups: ["render"]));

        // Assert
        report.Failure().ShouldBe("error: usermod -aG render example failed with exit code 1. Refused.");
    }

    [Theory]
    [InlineData("-o", null, "loginShell must be the absolute path of a shell")]
    [InlineData(null, "-o", "groups[0] must be the name of a group.")]
    public void A_shell_or_a_group_that_usermod_reads_as_an_option_is_refused(string? shell, string? group, string expected)
    {
        // Arrange
        string[] groups = group is null ? [] : [group];
        Action create = () => _ = IdleStep.Of(new AccountDeclaration(shell, groups, groups));

        // Act
        var exception = create.ShouldThrow<ArgumentException>();

        // Assert
        exception.Message.ShouldStartWith(expected, StringComparison.Ordinal);
    }

    [LinuxFact]
    public async Task An_account_name_that_usermod_reads_as_an_option_never_reaches_it()
    {
        // Arrange
        using AccountScenario host = new() { Row = "-o:x:1000:1000::/home/example:/bin/bash\n" };

        // Act
        var report = await StepRun.Apply(host.Step(groups: ["render"]));

        // Assert
        report.Steps[0].Observed.Reason.ShouldBe("getent does not report the account 1000.");
        host.System.Commands.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("0")]
    [InlineData("999")]
    [InlineData("render,sudo")]
    [InlineData("-G")]
    [InlineData("a b")]
    [InlineData("")]
    [InlineData(null)]
    public void A_group_that_is_no_name_is_refused(string? group)
    {
        // Arrange
        Action create = () => _ = IdleStep.Of(new AccountDeclaration(groups: [group!]));

        // Act
        var exception = create.ShouldThrow<ArgumentException>();

        // Assert
        exception.Message.ShouldStartWith("groups[0] must be the name of a group.", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("example-shell")]
    [InlineData("/usr/bin/../example-shell")]
    [InlineData("/usr/bin/a:b")]
    [InlineData("/usr/sbin/nologin")]
    [InlineData("/bin/false")]
    [InlineData("")]
    public void A_shell_that_is_no_path_or_ends_every_login_is_refused(string shell)
    {
        // Arrange
        Action create = () => _ = IdleStep.Of(new AccountDeclaration(shell));

        // Act
        var exception = create.ShouldThrow<ArgumentException>();

        // Assert
        exception.Message.ShouldStartWith("loginShell must be the absolute path of a shell", StringComparison.Ordinal);
    }

    [Fact]
    public void An_empty_declaration_is_refused()
    {
        // Arrange
        Action empty = static () => _ = IdleStep.Of(new AccountDeclaration());

        // Act
        var exception = empty.ShouldThrow<ArgumentException>();

        // Assert
        exception.Message.ShouldStartWith("groups must have at least one name when loginShell and umask are missing.", StringComparison.Ordinal);
    }
}
