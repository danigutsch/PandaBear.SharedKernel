using System.Runtime.Versioning;
using SharedKernel.Convergence;

namespace SharedKernel.Packages.Tests.Unit;

/// <summary>Tests the release assets as a step of a convergence run.</summary>
[Trait(TestTraitNames.CapabilityName, "Packages")]
public sealed class ExternalAssetsStepTests : IDisposable
{
    private readonly ExternalsScenario _scenario = new();

    [Fact]
    public async Task An_apply_installs_every_asset_and_a_failed_one_does_not_stop_the_others()
    {
        // Arrange
        _scenario.Executable("bin/good", [1], [1]);
        _scenario.Executable("bin/bad", [2], [3]);
        ExternalAssetsStep step = new(_scenario.Engine(), await _scenario.Configuration());

        // Act
        var report = await StepRuns.Apply(allowElevation: false, step);

        // Assert
        var result = report.Steps.ShouldHaveSingleItem();
        result.Executions.Select(static change => (change.Description, change.Outcome)).ShouldBe(
            [("install bin/good", ChangeOutcome.Applied), ("install bin/bad", ChangeOutcome.Failed)]);
        result.Remaining.ShouldNotBeNull().Descriptions().ShouldBe(["install bin/bad"]);
        report.IsComplete.ShouldBeFalse();
    }

    [Fact]
    public async Task An_asset_whose_target_cannot_take_it_is_named_and_not_supported()
    {
        // Arrange
        _scenario.Executable("bin/tool", [1], [1]);
        Directory.CreateDirectory(_scenario.Target("bin/tool"));
        ExternalAssetsStep step = new(_scenario.Engine(), await _scenario.Configuration());

        // Act
        var observation = await step.Observe(TestContext.Current.CancellationToken);

        // Assert
        var change = observation.PlannedChanges.ShouldHaveSingleItem();
        change.Description.ShouldBe("replace bin/tool: The target is a directory; an executable needs a file.");
        change.Privilege.ShouldBe(ChangePrivilege.Unsupported);
    }

    [Theory]
    [InlineData("tar.xz", new[] { "install bin/good: Applied" })]
    [InlineData(null, new[]
    {
        "install share/tool, or after the packages when its format needs a missing program: Applied", "install bin/good: Applied",
    })]
    public async Task An_asset_that_waits_for_its_decoder_is_installed_after_the_packages(string? format, string[] externals)
    {
        // Arrange
        await _scenario.DecodedArchive(format);
        _scenario.Executable("bin/good", [1], [1]);
        var program = _scenario.Programs.Find("xz");
        _scenario.Programs.Set("xz", null);
        ExternalAssetsStep step = new(_scenario.Engine(), await _scenario.Configuration());
        var packages = StepRuns.Idle("packages", () => _scenario.Programs.Set("xz", program));

        // Act
        var report = await StepRuns.Apply(allowElevation: false, step, packages, step.AfterPackages());

        // Assert
        report.IsComplete.ShouldBeTrue();
        report.Steps[0].Outcomes().ShouldBe(externals);
        report.Steps[2].Name.ShouldBe("externals-decoded");
        report.Steps[2].Outcomes().ShouldBe(["install share/tool: Applied"]);
    }

    [Fact]
    public async Task A_decoder_that_the_packages_do_not_bring_is_a_failure_with_its_reason()
    {
        // Arrange
        await _scenario.DecodedArchive("tar.xz");
        _scenario.Programs.Set("xz", null);
        ExternalAssetsStep step = new(_scenario.Engine(), await _scenario.Configuration());

        // Act
        var report = await StepRuns.Apply(allowElevation: false, step, StepRuns.Idle("packages", static () => { }), step.AfterPackages());

        // Assert
        report.IsComplete.ShouldBeFalse();
        report.Steps[0].Observed.Kind.ShouldBe(ObservationKind.Satisfied);
        report.Steps[2].Outcomes().ShouldHaveSingleItem().ShouldContain("xz was not found on PATH", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Other_content_than_the_pinned_one_fails_although_it_looks_like_a_format_without_its_decoder()
    {
        // Arrange
        await _scenario.DecodedArchive(format: null);
        _scenario.Downloads.Serve("tool", [.. ExternalSamples.Xz, 1]);
        _scenario.Programs.Set("xz", null);
        ExternalAssetsStep step = new(_scenario.Engine(), await _scenario.Configuration());

        // Act
        var report = await StepRuns.Apply(allowElevation: false, step, StepRuns.Idle("packages", static () => { }), step.AfterPackages());

        // Assert
        report.Steps[0].Executions.ShouldHaveSingleItem().Outcome.ShouldBe(ChangeOutcome.Failed);
        report.Steps[0].Outcomes().ShouldHaveSingleItem().ShouldContain("does not match its pinned digest", StringComparison.Ordinal);
        report.Steps[2].Observed.Kind.ShouldBe(ObservationKind.Blocked);
    }

    [Fact]
    public async Task Failed_packages_block_the_assets_that_waited_for_them()
    {
        // Arrange
        await _scenario.DecodedArchive("tar.xz");
        _scenario.Programs.Set("xz", null);
        ExternalAssetsStep step = new(_scenario.Engine(), await _scenario.Configuration());
        var packages = ConvergenceStep.From("packages", static _ => Task.FromResult(StepObservation.Blocked("refused")));

        // Act
        var report = await StepRuns.Apply(allowElevation: false, step, packages, step.AfterPackages());

        // Assert
        report.Steps[2].Observed.Reason.ShouldBe("Requires 'packages', which did not end satisfied.");
    }

    [Fact]
    public async Task Without_a_later_step_a_missing_decoder_fails_the_step()
    {
        // Arrange
        await _scenario.DecodedArchive("tar.xz");
        _scenario.Programs.Set("xz", null);
        ExternalAssetsStep step = new(_scenario.Engine(), await _scenario.Configuration());

        // Act
        var report = await StepRuns.Apply(allowElevation: false, step);

        // Assert
        report.Steps.ShouldHaveSingleItem().Outcomes().ShouldHaveSingleItem().ShouldContain("xz was not found on PATH", StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_archive_without_a_declared_format_is_ready_for_the_packages_when_its_content_needs_no_program()
    {
        // Arrange
        ArchiveItem file = new("readme.txt", "read me");
        _scenario.Archive("share/tool", ExternalSamples.Tar(file), await ExternalSamples.TreeSha256(file));
        _scenario.Programs.Set("xz", null);
        _scenario.Programs.Set("bzip2", null);
        ExternalAssetsStep step = new(_scenario.Engine(), await _scenario.Configuration());
        var isInstalled = false;
        var packages = StepRuns.Idle("packages", () => isInstalled = File.Exists(Path.Combine(_scenario.Target("share/tool"), "readme.txt")));

        // Act
        var report = await StepRuns.Apply(allowElevation: false, step, packages, step.AfterPackages());

        // Assert
        report.IsComplete.ShouldBeTrue();
        isInstalled.ShouldBeTrue("The packages can need the asset.");
    }

    [Fact]
    public async Task Only_a_missing_decoder_makes_an_outcome_wait()
    {
        // Arrange
        await _scenario.DecodedArchive(format: null);
        _scenario.Executable("bin/bad", [2], [3]);
        _scenario.Programs.Set("xz", null);
        var configuration = await _scenario.Configuration();

        // Act
        var report = await _scenario.Engine().Apply(configuration, TestContext.Current.CancellationToken);

        // Assert
        report.Outcomes.Select(static outcome => (outcome.Asset.Target, outcome.Installed, outcome.WaitsForDecoder)).ShouldBe(
            [("share/tool", false, true), ("bin/bad", false, false)]);
    }

    [Fact]
    public async Task An_asset_whose_declared_format_has_no_decoder_waits_and_other_assets_do_not()
    {
        // Arrange
        _scenario.Archive("share/declared", [1], new string('0', 64))["format"] = "tar.gz";
        _scenario.Archive("share/unknown", [1], new string('0', 64));
        _scenario.Executable("bin/raw", [1], [1]);
        _scenario.Executable("bin/bz2", [1], [1], "bz2");
        _scenario.Programs.Set("bzip2", null);

        // Act
        var plan = await _scenario.Plan();

        // Assert
        plan.Pending.Where(static asset => asset.WaitsForDecoder).Select(static asset => asset.Target).ShouldBe(["bin/bz2"]);
    }

    [LinuxTheory]
    [InlineData(ExternalsConfiguration.RelativePath)]
    [InlineData(".config")]
    [SupportedOSPlatform("linux")]
    public async Task A_declaration_that_another_account_can_change_is_not_trusted(string path)
    {
        // Arrange
        using var repository = ConfigurationRepository.Create("{}");
        ConfigurationRepository.Write(repository.Path, ExternalsConfiguration.RelativePath, """{ "version": 1 }"""u8.ToArray());
        var trusted = await ExternalsConfiguration.ReadTrusted(repository.Path, TestContext.Current.CancellationToken);
        var changed = Path.Combine(repository.Path, path);
        File.SetUnixFileMode(changed, File.GetUnixFileMode(changed) | UnixFileMode.GroupWrite);
        Func<Task> read = async () => _ = await ExternalsConfiguration.ReadTrusted(repository.Path, TestContext.Current.CancellationToken);

        // Act
        var exception = await read.ShouldThrow<InvalidOperationException>();

        // Assert
        trusted.Entries.ShouldBeEmpty();
        exception.Message.ShouldContain($"decides which programs are installed, so {path} must belong to the running account or root", StringComparison.Ordinal);
    }

    /// <inheritdoc />
    public void Dispose() => _scenario.Dispose();
}
