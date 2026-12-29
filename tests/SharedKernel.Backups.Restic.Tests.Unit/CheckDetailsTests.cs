using System.Runtime.Versioning;

namespace SharedKernel.Backups.Restic.Tests.Unit;

/// <summary>Tests what the findings tell in addition when the details are asked for.</summary>
[Trait(TestTraitNames.CapabilityName, "CheckDetails")]
[SupportedOSPlatform("linux")]
public sealed class CheckDetailsTests : IDisposable
{
    private static readonly BackupCheckOptions Detailed = new() { IncludesDetails = true };

    private readonly BackupScenario _scenario = new();

    [LinuxFact]
    public async Task Each_machine_tells_where_its_credentials_came_from_and_the_paths_of_its_snapshot()
    {
        // Arrange
        _scenario.InventoryJson = _scenario.InventoryJson.Replace("cupboard\"", "cupboard\", \"blockedBy\": \"a missing disk\"", StringComparison.Ordinal);
        _scenario.Options = Detailed;

        // Act
        var findings = await _scenario.CheckFleet();

        // Assert
        findings[0].Details.ShouldBe(["credentials: vault", @"path: C:\Users\example"]);
        findings[1].Details.ShouldBe(["credentials: credential file", @"path: C:\Users\example"]);
        findings[2].Message.ShouldBe("The machine is declared dormant.");
        findings[2].Details.ShouldBe(["reason: stored in a cupboard", "blocked by: a missing disk"]);
    }

    [LinuxFact]
    public async Task A_dormant_machine_that_nothing_blocks_has_only_a_reason()
    {
        // Arrange
        _scenario.Options = Detailed;

        // Act
        var findings = await _scenario.ProveMachine("spare");

        // Assert
        findings.ShouldHaveSingleItem().Details.ShouldBe(["reason: stored in a cupboard"]);
    }

    [LinuxFact]
    public async Task A_source_tells_the_same()
    {
        // Arrange
        _scenario.Options = Detailed;

        // Act
        var finding = await _scenario.CheckSource();

        // Assert
        finding.Details.ShouldBe(["credentials: credential file", $"path: {_scenario.Home}"]);
    }

    [LinuxFact]
    public async Task Only_the_snapshot_of_a_restore_proof_has_details()
    {
        // Arrange
        _scenario.Options = Detailed;

        // Act
        var findings = await _scenario.ProveMachine();

        // Assert
        findings.Select(static finding => finding.Details?.Count ?? 0).ShouldBe([2, 0]);
        findings[0].Details.ShouldBe(["credentials: vault", @"path: C:\Users\example"]);
    }

    [LinuxTheory]
    [InlineData("not a list", 0)]
    [InlineData("[]", 0)]
    [InlineData("[]", 1)]
    public async Task A_repository_without_a_readable_snapshot_still_tells_where_its_credentials_came_from(string snapshots, int exitCode)
    {
        // Arrange
        _scenario.Options = Detailed;
        _scenario.Snapshots = snapshots;
        _scenario.ListExitCode = exitCode;

        // Act
        var finding = await _scenario.CheckSource();

        // Assert
        finding.Verdict.ShouldNotBe(BackupVerdict.Passed);
        finding.Details.ShouldBe(["credentials: credential file"]);
    }

    [LinuxFact]
    public async Task Without_the_option_no_finding_has_details()
    {
        // Act
        var fleet = await _scenario.CheckFleet();
        var source = await _scenario.CheckSource();

        // Assert
        fleet.Append(source).Select(static finding => finding.Details).ShouldAllSatisfy(static details => details.ShouldBeNull());
    }

    /// <inheritdoc />
    public void Dispose() => _scenario.Dispose();
}
