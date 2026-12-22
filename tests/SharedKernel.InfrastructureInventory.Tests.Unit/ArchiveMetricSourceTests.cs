namespace SharedKernel.InfrastructureInventory.Tests.Unit;

/// <summary>Checks the archive metric contract independently of parsing or deployment.</summary>
public sealed class ArchiveMetricSourceTests
{
    [Theory]
    [InlineData("nightly", "48h", 172800, "age", "count", "delta", "config/entries.yml", "entries", "id", "active", "entry", false, true)]
    [InlineData("monthly", "5w", 3024000, "age", "count", null, "entries.yml", "enabled", null, null, null, false, true)]
    [InlineData("", "5w", 3, "age", "count", null, "entries.yml", "enabled", null, null, null, false, false)]
    [InlineData("c", "bogus", 3, "age", "count", null, "entries.yml", "enabled", null, null, null, false, false)]
    [InlineData("c", "5w", 0, "age", "count", null, "entries.yml", "enabled", null, null, null, false, false)]
    [InlineData("c", "5w", 3, "", "count", null, "entries.yml", "enabled", null, null, null, false, false)]
    [InlineData("c", "5w", 3, "age", "", null, "entries.yml", "enabled", null, null, null, false, false)]
    [InlineData("c", "5w", 3, "age", "count", " ", "entries.yml", "enabled", null, null, null, false, false)]
    [InlineData("c", "5w", 3, "age", "count", null, "../entries.yml", "enabled", null, null, null, false, false)]
    [InlineData("c", "5w", 3, "age", "count", null, "entries.yml", "", null, null, null, false, false)]
    [InlineData("c", "5w", 3, "age", "count", null, "entries.yml", "entries", "enabled", "enabled", "unit", false, false)]
    [InlineData("c", "5w", 3, "age", "count", null, "entries.yml", "entries", null, "enabled", "unit", false, false)]
    [InlineData("c", "5w", 3, "age", "count", null, "entries.yml", "entries", "id", "enabled", null, false, false)]
    [InlineData("c", "5w", 3, "age", "count", null, "entries.yml", "entries", null, null, null, true, false)]
    public void Each_producer_has_an_unambiguous_name_cadence_membership_and_measurements(string name, string step, int limit,
        string age, string count, string? pending, string file, string field, string? member, string? active, string? label,
        bool repeat, bool valid)
    {
        // Arrange
        var roster = new ArchiveMetricRoster(file, field, member, active, label);
        var archive = new ArchiveMetricSource(name, step, limit, age, count, pending, roster);
        var store = new VictoriaMetricsService("store", "example-1", "/srv/store", 30) { ArchiveChecks = repeat ? [archive, archive] : [archive] };

        // Act, Assert
        InventoryValidator.Validate(InventoryFixture.WithServices(store)).ShouldBeAcceptedWhen(valid);
    }

    [Fact]
    public void The_site_cannot_schedule_an_unbounded_number_of_independent_archive_reads()
    {
        // Arrange
        var roster = new ArchiveMetricRoster("entries.yml", "enabled", null, null, null);
        var sources = Enumerable.Range(1, 129).Select(i => new ArchiveMetricSource("producer-" + i, "2d", 100, "age", "count", null, roster)).ToArray();
        var store = new VictoriaMetricsService("store", "example-1", "/srv/store", 30) { ArchiveChecks = sources };

        // Act, Assert
        InventoryValidator.Validate(InventoryFixture.WithServices(store)).IsFailure.ShouldBeTrue();
    }
}
