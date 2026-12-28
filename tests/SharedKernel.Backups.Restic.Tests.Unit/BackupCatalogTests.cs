namespace SharedKernel.Backups.Restic.Tests.Unit;

/// <summary>Tests what the catalog accepts.</summary>
[Trait(TestTraitNames.CapabilityName, "BackupCatalog")]
public sealed class BackupCatalogTests
{
    private const string Entry = """ "name": "Notes", "platform": "linux", "path": "~/notes" """;
    private const string Exclusion = """ "platform": "linux", "pattern": "*.iso", "reason": "large", "recovery": "download it" """;

    [Theory]
    [InlineData("""{ "version": 2, "entries": [] }""", "$.version must be 1.")]
    [InlineData("""{ "version": 1 }""", "sharedkernel-backup-catalog.json is not valid")]
    [InlineData("""{ "version": 1, "entries": [], "unknown": 1 }""", "sharedkernel-backup-catalog.json is not valid at $.unknown")]
    [InlineData("""{ "version": 1, "entries": [{ ENTRY, "source": "backup", "unknown": 1 }] }""", "sharedkernel-backup-catalog.json is not valid at $.entries[0].unknown")]
    [InlineData("""{ "version": 1, "entries": [null] }""", "$.entries[0].value")]
    [InlineData("""{ "version": 1, "entries": [{ "name": " ", "platform": "linux", "path": "~/a", "source": "backup" }] }""", "$.entries[0].name")]
    [InlineData("""{ "version": 1, "entries": [{ "name": "a", "platform": "macos", "path": "~/a", "source": "backup" }] }""", "$.entries[0].platform must be linux or windows.")]
    [InlineData("""{ "version": 1, "entries": [{ "name": "a", "platform": "linux", "path": "a", "source": "backup" }] }""", "$.entries[0].path")]
    [InlineData("""{ "version": 1, "entries": [{ "name": "a", "platform": "linux", "path": "~/a*", "source": "backup" }] }""", "$.entries[0].path")]
    [InlineData("""{ "version": 1, "entries": [{ "name": "a", "platform": "windows", "path": "~/a", "source": "backup" }] }""", "$.entries[0].path")]
    [InlineData("""{ "version": 1, "entries": [{ ENTRY, "source": "cloud" }] }""", "$.entries[0].source")]
    [InlineData("""{ "version": 1, "entries": [{ ENTRY, "source": "backup", "recovery": "" }] }""", "$.entries[0].recovery")]
    [InlineData("""{ "version": 1, "entries": [{ ENTRY, "source": "backup", "declaration": "a" }] }""", "$.entries[0].declaration needs")]
    [InlineData("""{ "version": 1, "entries": [{ ENTRY, "source": "declared", "declaration": "../a" }] }""", "$.entries[0].declaration must")]
    [InlineData("""{ "version": 1, "entries": [{ ENTRY, "source": "backup" }, { ENTRY, "source": "backup" }] }""", "$.entries[1].name is used more than once")]
    [InlineData("""{ "version": 1, "entries": [], "exclusions": [{ "platform": "linux", "pattern": "!a", "reason": "a", "recovery": "a" }] }""", "$.exclusions[0].pattern must not start with !")]
    [InlineData("""{ "version": 1, "entries": [], "exclusions": [{ "platform": "bsd", "pattern": "a", "reason": "a", "recovery": "a" }] }""", "$.exclusions[0].platform")]
    [InlineData("""{ "version": 1, "entries": [], "exclusions": [{ "platform": "linux", "pattern": "a", "reason": "", "recovery": "a" }] }""", "$.exclusions[0].reason")]
    [InlineData("""{ "version": 1, "entries": [], "exclusions": [{ "platform": "linux", "pattern": "a", "reason": "a", "recovery": "" }] }""", "$.exclusions[0].recovery")]
    [InlineData("""{ "version": 1, "entries": [], "exclusions": [{ EXCLUSION }, { EXCLUSION }] }""", "$.exclusions[1].pattern is used more than once")]
    public async Task An_invalid_catalog_names_the_problem(string json, string expected)
    {
        // Arrange
        ArgumentNullException.ThrowIfNull(json);
        using CatalogScenario scenario = new();
        scenario.Write(BackupCatalog.RelativePath, json.Replace("ENTRY", Entry, StringComparison.Ordinal).Replace("EXCLUSION", Exclusion, StringComparison.Ordinal));

        // Act
        var read = async () => await BackupCatalog.Read(scenario.Root, TestContext.Current.CancellationToken);

        // Assert
        var exception = await read.ShouldThrow<InvalidOperationException>();
        exception.Message.ShouldContain(expected, StringComparison.Ordinal);
    }

    [SymbolicLinkFact]
    public async Task A_catalog_behind_a_link_is_refused()
    {
        // Arrange
        using CatalogScenario scenario = new();
        scenario.Write("other.json", """{ "version": 1, "entries": [] }""");
        Directory.CreateDirectory(Path.Join(scenario.Root, ".config"));
        File.CreateSymbolicLink(Path.Join(scenario.Root, BackupCatalog.RelativePath), Path.Join(scenario.Root, "other.json"));

        // Act
        var read = async () => await BackupCatalog.Read(scenario.Root, TestContext.Current.CancellationToken);

        // Assert
        await read.ShouldThrow<InvalidOperationException>();
    }
}
