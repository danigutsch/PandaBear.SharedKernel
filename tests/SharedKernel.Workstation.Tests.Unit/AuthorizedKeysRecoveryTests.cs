using System.Runtime.Versioning;
using SharedKernel.IO;
using static SharedKernel.Workstation.Tests.Unit.AuthorizedKeysScenario;

namespace SharedKernel.Workstation.Tests.Unit;

/// <summary>Tests every state that an interruption or another program can leave while <see cref="AuthorizedKeysStep"/> publishes.</summary>
[Trait(TestTraitNames.CapabilityName, "AuthorizedKeys")]
[SupportedOSPlatform("linux")]
public sealed class AuthorizedKeysRecoveryTests
{
    [LinuxTheory]
    [InlineData(false, "proposal")]
    [InlineData(true, "previous")]
    public async Task An_interrupted_exchange_leaves_a_complete_file_and_the_next_apply_finishes_it(bool isExchanged, string retained)
    {
        // Arrange
        using AuthorizedKeysScenario scenario = new();
        scenario.WithInstalled(Managed(1));
        await scenario.Interrupt(2, isExchanged);
        var interrupted = scenario.Published;

        // Act
        var plan = await StepRun.Plan(scenario.Step(2));
        var pending = scenario.Retained("pending");
        var report = await StepRun.Apply(scenario.Step(2));

        // Assert
        interrupted.ShouldBe(isExchanged ? Managed(2) : Managed(1));
        plan.Descriptions().ShouldBe(["finish an interrupted change of .ssh/authorized_keys with 1 declared and 0 other entries"]);
        pending.ShouldHaveSingleItem();
        report.IsComplete.ShouldBeTrue(report.Failure());
        scenario.Published.ShouldBe(Managed(2));
        scenario.Retained("pending").ShouldBeEmpty();
        scenario.Retained(retained).ShouldHaveSingleItem();
        scenario.Retained("previous").ShouldHaveSingleItem();
    }

    [LinuxTheory]
    [InlineData(false, "prepare")]
    [InlineData(false, "proposal")]
    [InlineData(true, "previous")]
    public async Task A_second_name_of_an_interrupted_exchange_is_removed(bool isExchanged, string kind)
    {
        // Arrange
        using AuthorizedKeysScenario scenario = new();
        scenario.WithInstalled(Managed(1));
        await scenario.Interrupt(2, isExchanged);
        var pending = scenario.Retained("pending").ShouldHaveSingleItem();
        var leftover = Path.Join(Path.GetDirectoryName(pending), $"{kind}.{Guid.NewGuid():N}");
        File.CreateHardLink(leftover, pending);

        // Act
        var report = await StepRun.Apply(scenario.Step(2));

        // Assert
        report.IsComplete.ShouldBeTrue(report.Failure());
        scenario.Published.ShouldBe(Managed(2));
        File.Exists(leftover).ShouldBeFalse();
    }

    [LinuxFact]
    public async Task A_second_name_of_an_interrupted_creation_is_removed()
    {
        // Arrange
        using AuthorizedKeysScenario scenario = new();
        _ = await StepRun.Apply(scenario.Step(1));
        var leftover = scenario.Home.PathOf($".ssh/.authorized_keys.{Guid.NewGuid():N}.tmp");
        File.CreateHardLink(leftover, scenario.Home.PathOf(Active));

        // Act
        var report = await StepRun.Apply(scenario.Step(1));

        // Assert
        report.IsComplete.ShouldBeTrue(report.Failure());
        scenario.Published.ShouldBe(Managed(1));
        File.Exists(leftover).ShouldBeFalse();
    }

    [LinuxFact]
    public async Task Another_second_name_of_the_staged_file_stays_and_is_reported()
    {
        // Arrange
        using AuthorizedKeysScenario scenario = new();
        scenario.WithInstalled(Managed(1));
        await scenario.Interrupt(2, isExchanged: false);
        var pending = scenario.Retained("pending").ShouldHaveSingleItem();
        var other = scenario.Home.PathOf("other");
        File.CreateHardLink(other, pending);

        // Act
        var report = await StepRun.Apply(scenario.Step(2));

        // Assert
        report.Steps[0].Observed.Reason!.ShouldContain("has several names", StringComparison.Ordinal);
        report.Steps[0].Observed.Reason!.ShouldContain($"{Path.GetFileName(Path.GetDirectoryName(pending))}/{Path.GetFileName(pending)}", StringComparison.Ordinal);
        File.Exists(other).ShouldBeTrue();
    }

    [LinuxFact]
    public async Task An_interruption_right_after_a_rollback_keeps_the_restored_file()
    {
        // Arrange
        using AuthorizedKeysScenario scenario = new();
        scenario.WithInstalled(Managed(1));
        await scenario.Interrupt(2, isExchanged: true);
        var pending = scenario.Retained("pending").ShouldHaveSingleItem();
        await File.AppendAllTextAsync(pending, Entry(9) + "\n", TestContext.Current.CancellationToken);
        AtomicExchange.TryExchange(pending, scenario.Home.PathOf(Active)).ShouldBeTrue();

        // Act
        var report = await StepRun.Apply(scenario.Step(2));

        // Assert
        report.IsComplete.ShouldBeTrue(report.Failure());
        scenario.Published.ShouldBe($"{Managed(2)}{Entry(9)}\n");
        scenario.Retained("proposal").ShouldHaveSingleItem();
    }

    [LinuxTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_change_of_another_program_at_the_exchange_comes_back(bool replacesFile)
    {
        // Arrange
        using AuthorizedKeysScenario scenario = new();
        scenario.WithInstalled(Managed(1));
        var edited = $"{Managed(1)}restrict {Entry(9)}\n";
        var path = scenario.Home.PathOf(Active);

        // Act
        var report = await StepRun.Apply(scenario.Step(2, (staged, active) =>
        {
            if (replacesFile)
            {
                AtomicFile.Replace(path, System.Text.Encoding.UTF8.GetBytes(edited), HomeFileModes.OwnerOnly);
            }
            else
            {
                File.WriteAllText(path, edited);
            }

            return AtomicExchange.TryExchange(staged, active);
        }));

        // Assert
        report.Failure().ShouldBe("error: Another program changed .ssh/authorized_keys at the same time, and its version was kept. Check it, and run the command again.");
        scenario.Published.ShouldBe(edited);
        scenario.Retained("rollback").ShouldHaveSingleItem();
        scenario.Retained("pending").ShouldBeEmpty();
    }

    [LinuxFact]
    public async Task Changes_on_both_sides_of_the_exchange_stay_for_the_user()
    {
        // Arrange
        using AuthorizedKeysScenario scenario = new();
        scenario.WithInstalled(Managed(1));

        // Act
        var first = await StepRun.Apply(scenario.Step(2, static (staged, active) =>
        {
            File.WriteAllText(active, "first");
            AtomicExchange.TryExchange(staged, active).ShouldBeTrue();
            File.WriteAllText(active, "second");
            return true;
        }));
        var second = await StepRun.Apply(scenario.Step(2));

        // Assert
        first.Failure()!.ShouldContain(".ssh/authorized_keys changed while it was published.", StringComparison.Ordinal);
        second.Steps[0].Observed.Kind.ShouldBe(ObservationKind.Blocked);
        scenario.Published.ShouldBe("second");
        var pending = await File.ReadAllTextAsync(scenario.Retained("pending").ShouldHaveSingleItem(), TestContext.Current.CancellationToken);
        pending.ShouldBe("first");
    }

    [LinuxFact]
    public async Task A_late_save_through_an_open_handle_stays_in_the_retained_file()
    {
        // Arrange
        using AuthorizedKeysScenario scenario = new();
        scenario.WithInstalled(Managed(1));
        await using FileStream editor = new(scenario.Home.PathOf(Active), FileMode.Append, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete);

        // Act
        var report = await StepRun.Apply(scenario.Step(2));
        await editor.WriteAsync("late\n"u8.ToArray(), TestContext.Current.CancellationToken);
        await editor.FlushAsync(TestContext.Current.CancellationToken);

        // Assert
        report.IsComplete.ShouldBeTrue(report.Failure());
        scenario.Published.ShouldBe(Managed(2));
        var previous = await File.ReadAllTextAsync(scenario.Retained("previous").ShouldHaveSingleItem(), TestContext.Current.CancellationToken);
        previous.ShouldBe(Managed(1) + "late\n");
    }

    [LinuxFact]
    public async Task A_file_system_without_an_exchange_keeps_the_file()
    {
        // Arrange
        using AuthorizedKeysScenario scenario = new();
        scenario.WithInstalled(Managed(1));

        // Act
        var report = await StepRun.Apply(scenario.Step(2, static (_, _) => false));

        // Assert
        report.Failure()!.ShouldContain("cannot exchange two names atomically", StringComparison.Ordinal);
        scenario.Published.ShouldBe(Managed(1));
        scenario.Retained("pending").ShouldBeEmpty();
    }

    [LinuxTheory]
    [InlineData("two")]
    [InlineData("other-device")]
    [InlineData("other-name")]
    [InlineData("removed-file")]
    [InlineData("wide-directory")]
    public async Task A_recovery_directory_that_is_not_clear_blocks_the_step(string problem)
    {
        // Arrange
        using AuthorizedKeysScenario scenario = new();
        scenario.WithInstalled(Managed(1));
        await scenario.Interrupt(2, isExchanged: true);
        var pending = scenario.Retained("pending").ShouldHaveSingleItem();
        switch (problem)
        {
            case "two":
                File.Copy(pending, pending + "0");
                break;
            case "other-device":
                File.Move(pending, pending.Replace("pending.desk.", "pending.other.", StringComparison.Ordinal));
                break;
            case "other-name":
                File.Move(pending, Path.Join(Path.GetDirectoryName(pending), "pending.desk"));
                break;
            case "removed-file":
                File.Delete(scenario.Home.PathOf(Active));
                break;
            default:
                File.SetUnixFileMode(scenario.Home.PathOf(Recovery), HomeFileModes.OwnerOnlyDirectory | UnixFileMode.GroupExecute);
                break;
        }

        // Act
        var report = await StepRun.Apply(scenario.Step(2));

        // Assert
        report.Steps[0].Observed.Kind.ShouldBe(ObservationKind.Blocked);
        report.Steps[0].Observed.Reason!.ShouldContain(".ssh/.example-recovery", StringComparison.Ordinal);
    }

    [LinuxFact]
    public async Task Staged_and_displaced_files_are_for_their_owner_only()
    {
        // Arrange
        using AuthorizedKeysScenario scenario = new();
        scenario.WithInstalled(Managed(1));
        UnixFileMode staged = default;

        // Act
        _ = await StepRun.Apply(scenario.Step(2, (first, second) =>
        {
            staged = File.GetUnixFileMode(first);
            return AtomicExchange.TryExchange(first, second);
        }));

        // Assert
        staged.ShouldBe(HomeFileModes.OwnerOnly);
        scenario.Home.ModeOf(Recovery).ShouldBe(HomeFileModes.OwnerOnlyDirectory);
    }
}
