namespace SharedKernel.InfrastructureInventory.Yaml.Tests.Unit;

/// <summary>Exercises the archive schema through the same site file consumed by the operator.</summary>
public sealed class ArchiveMetricSchemaTests
{
    private static string Site => Path.Join(AppContext.BaseDirectory, "Sites", "archive-health.yaml");

    [Fact]
    public async Task Reads_both_rosters_and_the_optional_unfinished_query()
    {
        // Act
        var result = await InventoryYamlReader.ReadFile(Site, TestContext.Current.CancellationToken);

        // Assert
        var checks = result.ShouldBeSuccess().Services.OfType<VictoriaMetricsService>().ShouldHaveSingleItem().ArchiveChecks;
        checks.Count.ShouldBe(2);
        checks[0].Name.ShouldBe("nightly");
        checks[0].MaxAgeSeconds.ShouldBe(172800);
        checks[0].Roster.ShouldBe(new("sources.yaml", "archives", "id", "active", "archive"));
        checks[0].Unfinished.ShouldBeNull();
        checks[1].Name.ShouldBe("monthly");
        checks[1].Roster.ShouldBe(new("sources.yaml", "monthly_export", null, null, null));
        checks[1].Unfinished.ShouldBe("max(workshop_export_started_seconds) - max(workshop_export_completed_seconds)");
    }

    [Theory]
    [InlineData("archiveChecks:", "archiveChecks: {}\n    other:")]
    [InlineData("- name: nightly", "- not-a-check\n      - name: nightly")]
    [InlineData("maxAgeSeconds: 172800", "maxAgeSeconds: nope")]
    [InlineData("{file: sources.yaml, field: monthly_export}", "invalid")]
    [InlineData("field: archives, member: id", "field: archives, other: id")]
    [InlineData("unfinished: max(workshop_export_started_seconds) - max(workshop_export_completed_seconds)", "unfinished: []")]
    public async Task Refuses_malformed_archive_declarations_at_the_site_boundary(string original, string replacement)
    {
        // Arrange
        var document = await File.ReadAllTextAsync(Site, TestContext.Current.CancellationToken);

        // Act
        var result = InventoryYamlReader.Read(document.Replace(original, replacement, StringComparison.Ordinal));

        // Assert
        result.IsFailure.ShouldBeTrue();
    }
}
