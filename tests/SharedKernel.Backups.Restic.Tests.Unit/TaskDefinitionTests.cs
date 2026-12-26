namespace SharedKernel.Backups.Restic.Tests.Unit;

/// <summary>Tests how a registered task is judged.</summary>
[Trait(TestTraitNames.CapabilityName, "WindowsBackupTask")]
public sealed class TaskDefinitionTests : IDisposable
{
    private readonly WindowsTaskScenario _scenario = new();

    /// <summary>Registers the declared task without the plan.</summary>
    public TaskDefinitionTests() => _scenario.Store.Task = new RegisteredTask(_scenario.Definition.Render(WindowsTaskScenario.Day), true, true);

    [Fact]
    public void The_rendered_task_is_current()
    {
        // Act
        var state = _scenario.Definition.Inspect(_scenario.Store.Task, WindowsTaskScenario.Day);

        // Assert
        state.ShouldBe(TaskState.Current);
    }

    [Fact]
    public void Values_that_mean_the_same_are_current()
    {
        // Arrange
        _scenario.Edit("</Settings>", "<ExecutionTimeLimit>P3D</ExecutionTimeLimit></Settings>");
        _scenario.Edit("<RandomDelay>PT1H", "<ExecutionTimeLimit>PT4320M</ExecutionTimeLimit><RandomDelay>PT60M");
        _scenario.Edit(WindowsTaskScenario.Sid, @"example\PERSON");

        // Act
        var state = _scenario.Definition.Inspect(_scenario.Store.Task, WindowsTaskScenario.Day);

        // Assert
        state.ShouldBe(TaskState.Current);
    }

    [Fact]
    public void A_task_without_a_random_delay_is_current()
    {
        // Arrange
        _scenario.Declare(static declaration => declaration with { RandomDelayMinutes = 0 });
        RegisteredTask task = new(_scenario.Definition.Render(WindowsTaskScenario.Day), true, true);

        // Act
        var state = _scenario.Definition.Inspect(task, WindowsTaskScenario.Day);

        // Assert
        state.ShouldBe(TaskState.Current);
        task.Xml.ShouldNotContain("RandomDelay", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("PT1H", "PT2H")]
    [InlineData("T12:00:00", "T13:00:00")]
    [InlineData("T12:00:00", "T12:00:00Z")]
    [InlineData("2026-11-20T", "2026-11-22T")]
    [InlineData("HighestAvailable", "LeastPrivilege")]
    [InlineData("S4U", "Password")]
    [InlineData("<DaysInterval>1", "<DaysInterval>2")]
    [InlineData("<StartWhenAvailable>true", "<StartWhenAvailable>false")]
    [InlineData("<Enabled>true", "<Enabled>false")]
    [InlineData("<Settings>", "<Settings><RunOnlyIfIdle>true</RunOnlyIfIdle>")]
    [InlineData("<Settings>", "<Settings><RestartOnFailure />")]
    [InlineData("<Settings>", "<Settings><DeleteExpiredTaskAfter>PT0S</DeleteExpiredTaskAfter>")]
    [InlineData("IgnoreNew", "Parallel")]
    [InlineData("</Settings>", "<ExecutionTimeLimit>PT1S</ExecutionTimeLimit></Settings>")]
    [InlineData("</Principal>", "<RequiredPrivileges><Privilege>SeChangeNotifyPrivilege</Privilege></RequiredPrivileges></Principal>")]
    [InlineData("</CalendarTrigger>", "<Repetition /></CalendarTrigger>")]
    [InlineData("--sha256 B", "--sha256 C")]
    [InlineData("<WorkingDirectory>C:", "<WorkingDirectory>D:")]
    public void A_changed_task_of_the_same_owner_is_managed(string before, string after)
    {
        // Arrange
        ArgumentNullException.ThrowIfNull(before);
        ArgumentNullException.ThrowIfNull(after);
        _scenario.Edit(before, after);

        // Act
        var state = _scenario.Definition.Inspect(_scenario.Store.Task, WindowsTaskScenario.Day);

        // Assert
        state.ShouldBe(TaskState.Managed);
    }

    [Theory]
    [InlineData(WindowsTaskScenario.Sid, "S-1-5-18")]
    [InlineData("backup-worker.", "something-else.")]
    [InlineData(@"C:\Tools\Backup\backup-worker.", @"C:\Tools\Other_\backup-worker.")]
    [InlineData(".exe<", ".cmd<")]
    [InlineData("<Source>Example.Backup", "<Source>Other")]
    [InlineData("<Actions Context=\"Owner\">", "<Actions Context=\"Other\">")]
    [InlineData("<UserId>", "<GroupId>S-1-5-32-544</GroupId><UserId>")]
    [InlineData("mit/task\"", "mit/other\"")]
    public void Another_action_or_account_is_unknown(string before, string after)
    {
        // Arrange
        ArgumentNullException.ThrowIfNull(before);
        ArgumentNullException.ThrowIfNull(after);
        _scenario.Edit(before, after);

        // Act
        var state = _scenario.Definition.Inspect(_scenario.Store.Task, WindowsTaskScenario.Day);

        // Assert
        state.ShouldBe(TaskState.Unknown);
    }

    [Fact]
    public void A_program_whose_name_holds_no_digest_is_unknown()
    {
        // Arrange
        _scenario.Edit(_scenario.Definition.Worker.Sha256, new string('z', 64));

        // Act
        var state = _scenario.Definition.Inspect(_scenario.Store.Task, WindowsTaskScenario.Day);

        // Assert
        state.ShouldBe(TaskState.Unknown);
    }

    [Theory]
    [InlineData(false, true, "Unknown")]
    [InlineData(true, false, "Managed")]
    public void The_owner_and_the_access_rules_of_a_task_count(bool hasKnownOwner, bool isProtected, string expected)
    {
        // Arrange
        var task = _scenario.Store.Task! with { HasKnownOwner = hasKnownOwner, IsProtected = isProtected };

        // Act
        var state = _scenario.Definition.Inspect(task, WindowsTaskScenario.Day);

        // Assert
        state.ToString().ShouldBe(expected);
    }

    [Theory]
    [InlineData("not XML secret-text")]
    [InlineData("<!DOCTYPE secret-text [<!ENTITY a 'b'>]><Task />")]
    public void A_definition_that_is_not_understood_is_refused_without_its_text(string xml)
    {
        // Arrange
        Action inspect = () => _scenario.Definition.Inspect(new RegisteredTask(xml, true, true), WindowsTaskScenario.Day);

        // Act
        var exception = inspect.ShouldThrow<InvalidOperationException>();

        // Assert
        exception.ToString().ShouldNotContain("secret-text", StringComparison.Ordinal);
    }

    /// <inheritdoc />
    public void Dispose() => _scenario.Dispose();
}
