using System.Text;
using SharedKernel.Testing;

namespace SharedKernel.InfrastructureInventory.Yaml.Tests.Unit;

/// <summary>Reads the accepted roster shapes safely from local versioned inputs.</summary>
public sealed class MetricArchiveRosterFileTests
{
    [Theory]
    [InlineData("enabled: TRUE", true, 1)]
    [InlineData("enabled: false", true, 0)]
    [InlineData("other: no-ceremony-yet", true, 0)]
    [InlineData("enabled: null", false, 0)]
    [InlineData("enabled: [true]", false, 0)]
    [InlineData("[true]", false, 0)]
    [InlineData("enabled: true\nenabled: false", false, 0)]
    public async Task A_single_optional_export_uses_its_original_flag_including_a_site_before_its_first_ceremony(
        string yaml, bool valid, int count)
    {
        // Arrange
        using var root = new TemporaryDirectory();
        var roster = new ArchiveMetricRoster("entries.yml", "enabled", null, null, null);
        var source = new ArchiveMetricSource("manual", "4w", 100, "age", "items", "later", roster);
        await File.WriteAllTextAsync(Path.Join(root.Path, "entries.yml"), yaml, new UTF8Encoding(true), TestContext.Current.CancellationToken);

        // Act
        var result = await MetricArchiveRosterFile.Read(root.Path, source, TestContext.Current.CancellationToken);

        // Assert
        result.IsSuccess.ShouldBe(valid);
        if (valid)
        {
            result.Value.Count.ShouldBe(count);
        }
    }

    [Theory]
    [InlineData("entries: [{name: workshop, on: true}]", true)]
    [InlineData("other: [ignored]", false)]
    [InlineData("entries: [not-a-record]", false)]
    [InlineData("entries: [{name: '', on: true}]", false)]
    [InlineData("entries: [{name: north, on: true}, {name: north, on: false}]", false)]
    [InlineData("entries: [{name: north}]", false)]
    public async Task A_multi_archive_producer_requires_a_complete_and_distinct_roster(string yaml, bool valid)
    {
        // Arrange
        using var root = new TemporaryDirectory();
        var roster = new ArchiveMetricRoster("roster.yml", "entries", "name", "on", "archive");
        var source = new ArchiveMetricSource("scheduled", "2d", 100, "age", "items", null, roster);
        await File.WriteAllTextAsync(Path.Join(root.Path, "roster.yml"), yaml, TestContext.Current.CancellationToken);

        // Act
        var result = await MetricArchiveRosterFile.Read(root.Path, source, TestContext.Current.CancellationToken);

        // Assert
        result.IsSuccess.ShouldBe(valid);
        if (valid)
        {
            result.Value.ShouldBe(["workshop"]);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task The_reader_rejects_oversized_files_and_rosters_before_any_native_query(bool manyEntries)
    {
        // Arrange
        using var root = new TemporaryDirectory();
        var roster = new ArchiveMetricRoster("roster.yml", "entries", "name", "on", "archive");
        var source = new ArchiveMetricSource("scheduled", "2d", 100, "age", "items", null, roster);
        var body = manyEntries ? "entries:\n" + string.Concat(Enumerable.Repeat("  - {name: sample, on: false}\n", 1025)) : new string('x', 1024 * 1024 + 1);
        await File.WriteAllTextAsync(Path.Join(root.Path, "roster.yml"), body, TestContext.Current.CancellationToken);

        // Act
        var result = await MetricArchiveRosterFile.Read(root.Path, source, TestContext.Current.CancellationToken);

        // Assert
        result.IsFailure.ShouldBeTrue();
    }
}
