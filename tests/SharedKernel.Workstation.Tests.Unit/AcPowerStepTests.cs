using System.ComponentModel;

namespace SharedKernel.Workstation.Tests.Unit;

/// <summary>Tests how <see cref="AcPowerStep"/> sets and activates the timeouts.</summary>
[Trait(TestTraitNames.CapabilityName, "AcPower")]
public sealed class AcPowerStepTests
{
    private static readonly AcPowerDeclaration Declaration = new(0, 3600, @"SOFTWARE\Example\PendingPowerActivation");

    [Fact]
    public async Task Timeouts_that_match_and_are_active_need_no_change()
    {
        // Arrange
        var store = new FakePowerStore().With(0, 3600);

        // Act
        var observation = await StepRun.Plan(new AcPowerStep(Declaration, store));

        // Assert
        observation.Kind.ShouldBe(ObservationKind.Satisfied);
    }

    [Fact]
    public async Task A_plan_names_the_scheme_and_changes_nothing()
    {
        // Arrange
        var store = new FakePowerStore().With(0, 60);

        // Act
        var observation = await StepRun.Plan(new AcPowerStep(Declaration, store));

        // Assert
        observation.Descriptions().ShouldBe(
        [
            $"set the hibernate timeout on mains power of the scheme {store.Scheme} to 3600 seconds",
            $"activate the settings of the scheme {store.Scheme}",
        ]);
        observation.PlannedChanges.ShouldAllSatisfy(static change => change.Privilege.ShouldBe(ChangePrivilege.Elevated));
        store.Changes.ShouldBeEmpty();
    }

    [Fact]
    public async Task An_apply_marks_the_scheme_before_the_first_write_and_unmarks_it_after_the_activation()
    {
        // Arrange
        FakePowerStore store = new();

        // Act
        var report = await StepRun.Apply(new AcPowerStep(Declaration, store));

        // Assert
        report.IsComplete.ShouldBeTrue(report.Failure());
        store.Changes.ShouldBe(["mark", "standby=0", "mark", "hibernate=3600", "activate", "unmark"]);
    }

    [Fact]
    public async Task Settings_that_an_interrupted_run_wrote_are_activated()
    {
        // Arrange
        var store = new FakePowerStore { IsPending = true }.With(0, 3600);

        // Act
        var report = await StepRun.Apply(new AcPowerStep(Declaration, store));

        // Assert
        report.IsComplete.ShouldBeTrue(report.Failure());
        store.Changes.ShouldBe(["activate", "unmark"]);
    }

    [Fact]
    public async Task Another_active_scheme_stops_the_apply_and_keeps_the_marker()
    {
        // Arrange
        FakePowerStore store = new();
        store.OnChange = change =>
        {
            if (change == "standby=0")
            {
                store.Scheme = new Guid("aaaaaaaa-0000-0000-0000-000000000002");
            }
        };

        // Act
        var report = await StepRun.Apply(new AcPowerStep(Declaration, store));

        // Assert
        report.Failure().ShouldBe("error: Another power scheme became active. Plan again before an apply.");
        store.Changes.ShouldBe(["mark", "standby=0"]);
        store.IsPending.ShouldBeTrue();
    }

    [Fact]
    public async Task A_failed_activation_keeps_the_marker()
    {
        // Arrange
        FakePowerStore store = new() { OnChange = static change => _ = change == "activate" ? throw new Win32Exception(5, "Access is denied.") : 0 };

        // Act
        var report = await StepRun.Apply(new AcPowerStep(Declaration, store));

        // Assert
        report.Failure().ShouldBe("error: Access is denied.");
        store.IsPending.ShouldBeTrue();
    }

    [Theory]
    [InlineData("SOFTWARE")]
    [InlineData(@"SOFTWARE\Example")]
    [InlineData(@"SYSTEM\Example\Marker")]
    [InlineData(@"SOFTWARE\\Marker")]
    [InlineData("")]
    public void A_marker_key_that_is_not_a_key_of_its_own_is_refused(string markerKey)
    {
        // Arrange
        Action create = () => _ = new AcPowerStep(new AcPowerDeclaration(0, 0, markerKey), new FakePowerStore());

        // Act
        var exception = create.ShouldThrow<ArgumentException>();

        // Assert
        exception.Message.ShouldStartWith("markerKey must be a key of its own", StringComparison.Ordinal);
    }
}
