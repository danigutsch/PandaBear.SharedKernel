namespace SharedKernel.Workstation.Tests.Unit;

/// <summary>Tests how <see cref="WslBootStep"/> registers the task that starts a WSL distribution with Windows.</summary>
[Trait(TestTraitNames.CapabilityName, "WslBoot")]
public sealed class WslBootStepTests
{
    private readonly WslBootScenario _host = new();

    [Fact]
    public async Task A_missing_task_is_planned_and_then_registered_once()
    {
        // Act
        var observation = await StepRun.Plan(_host.Step());
        var report = await StepRun.Apply(_host.Step());

        // Assert
        observation.Descriptions().ShouldBe(["register the scheduled task example-boot, which starts Ubuntu-Test with Windows"]);
        observation.PlannedChanges.ShouldHaveSingleItem().Privilege.ShouldBe(ChangePrivilege.Elevated);
        report.IsComplete.ShouldBeTrue(report.Failure());
        _host.Store.Registrations.ShouldBe([false]);
        await StepRun.ShouldBeSatisfied(_host.Step());
    }

    [Fact]
    public void The_task_runs_without_administrator_rights_or_a_password()
    {
        // Act
        var definition = WslBootScenario.Declared;

        // Assert
        definition.ShouldContain("<LogonType>S4U</LogonType><RunLevel>LeastPrivilege</RunLevel>", StringComparison.Ordinal);
        definition.ShouldContain("<Arguments>-d Ubuntu-Test --exec /bin/true</Arguments>", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("<RunLevel>LeastPrivilege</RunLevel>", "")]
    [InlineData("<UserId>S-1-5-21-1-2-3-1001</UserId>", @"<UserId>pc\operator</UserId>")]
    [InlineData("<BootTrigger><Enabled>true</Enabled>", "<BootTrigger>")]
    [InlineData("<Interval>PT1M</Interval><Duration>PT5M</Duration>", "<Interval>PT60S</Interval><Duration>PT5M</Duration><StopAtDurationEnd>false</StopAtDurationEnd>")]
    [InlineData("</URI>", @"</URI><Author>PC\Operator</Author>")]
    [InlineData("</Settings>", "<Priority>7</Priority><IdleSettings><StopOnIdleEnd>1</StopOnIdleEnd><WaitTimeout>PT60M</WaitTimeout></IdleSettings></Settings>")]
    public async Task Another_spelling_of_the_same_task_is_current(string declared, string registered)
    {
        // Arrange
        _host.Register(declared, registered);

        // Act
        var observation = await StepRun.Plan(_host.Step());

        // Assert
        observation.Descriptions().ShouldBeEmpty();
        observation.Reason.ShouldBeNull();
    }

    [Theory]
    [InlineData("<LogonType>S4U</LogonType>", "<LogonType>Password</LogonType>")]
    [InlineData("<RunLevel>LeastPrivilege</RunLevel>", "<RunLevel>HighestAvailable</RunLevel>")]
    [InlineData("--exec /bin/true", "--exec dbus-launch true")]
    [InlineData("-d Ubuntu-Test", "-d Other")]
    [InlineData("S-1-5-21-1-2-3-1001", "S-1-5-21-1-2-3-1002")]
    [InlineData("<ExecutionTimeLimit>PT0S</ExecutionTimeLimit>", "")]
    [InlineData("<StartWhenAvailable>true</StartWhenAvailable>", "")]
    [InlineData("<Enabled>true</Enabled><ExecutionTimeLimit>", "<Enabled>false</Enabled><ExecutionTimeLimit>")]
    [InlineData("<Repetition><Interval>PT1M</Interval><Duration>PT5M</Duration></Repetition>", "")]
    [InlineData("<BootTrigger><Enabled>true</Enabled><Repetition><Interval>PT1M</Interval><Duration>PT5M</Duration></Repetition></BootTrigger>", "")]
    [InlineData("<BootTrigger><Enabled>true</Enabled><Repetition><Interval>PT1M</Interval><Duration>PT5M</Duration></Repetition></BootTrigger>", "<LogonTrigger />")]
    [InlineData("</BootTrigger>", "</BootTrigger><BootTrigger />")]
    [InlineData("</BootTrigger>", "<Delay>PT5M</Delay></BootTrigger>")]
    [InlineData("</Exec>", "</Exec><Exec><Command>extra.exe</Command></Exec>")]
    [InlineData("</Settings>", "<RunOnlyIfNetworkAvailable>true</RunOnlyIfNetworkAvailable></Settings>")]
    [InlineData("Context=\"Owner\"", "Context=\"Elsewhere\"")]
    public async Task Another_definition_is_replaced(string declared, string registered)
    {
        // Arrange
        _host.Register(declared, registered);

        // Act
        var report = await StepRun.Apply(_host.Step());

        // Assert
        report.IsComplete.ShouldBeTrue(report.Failure());
        _host.Store.Registrations.ShouldBe([true]);
        await StepRun.ShouldBeSatisfied(_host.Step());
    }

    [Fact]
    public async Task A_task_that_another_account_can_change_is_replaced()
    {
        // Arrange
        _host.Register("Ubuntu-Test", "Ubuntu-Test", isProtected: false);

        // Act
        var observation = await StepRun.Plan(_host.Step());

        // Assert
        observation.Descriptions().ShouldBe(["replace the scheduled task example-boot, with access only for administrators and your account"]);
    }

    [Theory]
    [InlineData("wsl.exe</Command>", "other.exe</Command>", "The scheduled task example-boot starts another program. Review that task first, or declare another name.")]
    [InlineData("<ExecutionTimeLimit>PT0S", "<ExecutionTimeLimit>soon", "The definition of the scheduled task example-boot is not understood.")]
    public async Task A_task_that_is_not_recognized_blocks_the_step(string declared, string registered, string reason)
    {
        // Arrange
        _host.Register(declared, registered);

        // Act
        var report = await StepRun.Apply(_host.Step());

        // Assert
        report.Steps.ShouldHaveSingleItem().Observed.Reason.ShouldBe(reason);
        _host.Store.Registrations.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("Absent", "The WSL distribution Absent is not registered for this account.")]
    [InlineData("-d", "The name of the distribution must have only letters, digits, ., _, and -.")]
    [InlineData("Ubuntu-Test --exec other", "The name of the distribution must have only letters, digits, ., _, and -.")]
    public async Task Only_a_registered_name_without_quoting_is_accepted(string distribution, string reason)
    {
        // Act
        var observation = await StepRun.Plan(_host.Step(distribution));

        // Assert
        observation.Reason.ShouldBe(reason);
    }

    [Fact]
    public async Task A_registration_that_windows_does_not_keep_is_a_failure()
    {
        // Arrange
        _host.Store.Ignores = true;

        // Act
        var report = await StepRun.Apply(_host.Step());

        // Assert
        report.Failure().ShouldBe("error: Task Scheduler did not keep the declared task.");
    }
}
