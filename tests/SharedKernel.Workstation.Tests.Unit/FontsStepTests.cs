using System.Runtime.Versioning;

namespace SharedKernel.Workstation.Tests.Unit;

/// <summary>Tests how <see cref="FontsStep"/> registers the fonts of an account.</summary>
[Trait(TestTraitNames.CapabilityName, "Fonts")]
public sealed class FontsStepTests : IDisposable
{
    private readonly FontsScenario _host = new();

    [Fact]
    public async Task An_apply_registers_the_file_once()
    {
        // Arrange
        _host.Download();

        // Act
        var report = await StepRun.Apply(_host.Step());

        // Assert
        report.IsComplete.ShouldBeTrue(report.Failure());
        _host.Store.Entries[FontsScenario.Entry].ShouldBe(_host.File);
        await StepRun.ShouldBeSatisfied(_host.Step());
    }

    [Fact]
    public async Task A_plan_names_a_font_that_is_not_downloaded_yet_and_registers_nothing()
    {
        // Act
        var observation = await StepRun.Plan(_host.Step());

        // Assert
        observation.PlannedChanges.ShouldHaveSingleItem().Privilege.ShouldBe(ChangePrivilege.Unprivileged);
        observation.Descriptions().ShouldBe(["register the font Example.ttf"]);
        _host.Store.Entries.ShouldBeEmpty();
    }

    [Fact]
    public async Task An_apply_without_the_file_registers_nothing()
    {
        // Act
        var report = await StepRun.Apply(_host.Step());

        // Assert
        report.Failure().ShouldBe($"error: {_host.File} does not exist. Install the font first.");
        _host.Store.Entries.ShouldBeEmpty();
    }

    [Fact]
    public async Task An_entry_of_another_file_is_replaced()
    {
        // Arrange
        _host.Download();
        _host.Store.Entries[FontsScenario.Entry] = "elsewhere.ttf";

        // Act
        _ = await StepRun.Apply(_host.Step());

        // Assert
        _host.Store.Entries[FontsScenario.Entry].ShouldBe(_host.File);
    }

    [Fact]
    public async Task An_entry_that_windows_does_not_keep_is_a_failure()
    {
        // Arrange
        _host.Download();
        _host.Store.LosesWrites = true;

        // Act
        var report = await StepRun.Apply(_host.Step());

        // Assert
        report.Failure().ShouldBe("error: Windows did not keep the font Example.ttf.");
    }

    [WindowsFact]
    [SupportedOSPlatform("windows")]
    public async Task A_real_windows_without_the_entry_plans_it()
    {
        // Arrange
        FontsStep step = new(new FontsDeclaration(["Example.ttf"]), _host.Home, new WindowsFontStore { Key = @"Software\SharedKernel.Tests\NoFonts" });

        // Act
        var observation = await StepRun.Plan(step);

        // Assert
        observation.Reason.ShouldBeNull();
        observation.PlannedChanges.ShouldHaveSingleItem();
    }

    /// <inheritdoc />
    public void Dispose() => _host.Dispose();
}
