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
    [InlineData("""{ "version": 1, "entries": [{ "name": "a", "platform": "bsd", "path": "~/a", "source": "backup" }] }""", "$.entries[0].platform must be linux, wsl, windows, macos, or android.")]
    [InlineData("""{ "version": 1, "entries": [{ "name": "a", "platform": "linux", "path": "a", "source": "backup" }] }""", "$.entries[0].path")]
    [InlineData("""{ "version": 1, "entries": [{ "name": "a", "platform": "linux", "path": "~/a*", "source": "backup" }] }""", "$.entries[0].path")]
    [InlineData("""{ "version": 1, "entries": [{ "name": "a", "platform": "windows", "path": "~/a", "source": "backup" }] }""", "$.entries[0].path")]
    [InlineData("""{ "version": 1, "entries": [{ ENTRY, "source": "cloud" }] }""", "$.entries[0].source")]
    [InlineData("""{ "version": 1, "entries": [{ ENTRY, "source": "backup", "recovery": "" }] }""", "$.entries[0].recovery")]
    [InlineData("""{ "version": 1, "entries": [{ ENTRY, "source": "backup", "declaration": "a" }] }""", "$.entries[0].declaration needs")]
    [InlineData("""{ "version": 1, "entries": [{ ENTRY, "source": "declared", "declaration": "../a" }] }""", "$.entries[0].declaration must")]
    [InlineData("""{ "version": 1, "entries": [{ ENTRY, "source": "declared", "declaration": "a\nb" }] }""", "$.entries[0].declaration must be a path relative to the repository root.")]
    [InlineData("""{ "version": 1, "entries": [{ ENTRY, "source": "backup" }, { ENTRY, "source": "backup" }] }""", "$.entries[1].name is used more than once")]
    [InlineData("""{ "version": 1, "entries": [], "exclusions": [{ "platform": "linux", "pattern": "!a", "reason": "a", "recovery": "a" }] }""", "$.exclusions[0].pattern must not start with !")]
    [InlineData("""{ "version": 1, "entries": [], "exclusions": [{ "platform": "bsd", "pattern": "a", "reason": "a", "recovery": "a" }] }""", "$.exclusions[0].platform")]
    [InlineData("""{ "version": 1, "entries": [], "exclusions": [{ "platform": "linux", "pattern": "a", "reason": "", "recovery": "a" }] }""", "$.exclusions[0].reason")]
    [InlineData("""{ "version": 1, "entries": [], "exclusions": [{ "platform": "linux", "pattern": "a", "reason": "a", "recovery": "" }] }""", "$.exclusions[0].recovery")]
    [InlineData("""{ "version": 1, "entries": [], "exclusions": [{ EXCLUSION }, { EXCLUSION }] }""", "$.exclusions[1].pattern is used more than once")]
    [InlineData("""{ "version": 1, "entries": [], "exclusions": [{ "platform": "macos", "pattern": "a", "reason": "a", "recovery": "a" }] }""", "$.exclusions[0].platform must be linux or windows.")]
    [InlineData("""{ "version": 1, "entries": [{ "name": "a", "platform": "macos", "path": "~/a", "source": "backup" }] }""", "$.entries[0].source must be declared or excluded, because no backup can be declared for macos and android.")]
    [InlineData("""{ "version": 1, "entries": [{ "name": "a", "platform": "android", "path": "Settings", "source": "backup" }] }""", "$.entries[0].source must be declared or excluded, because no backup can be declared for macos and android.")]
    [InlineData("""{ "version": 1, "entries": [{ "name": "a", "platform": "macos", "path": "a", "source": "excluded" }] }""", "$.entries[0].path must be an absolute path or below ~/.")]
    [InlineData("""{ "version": 1, "entries": [{ "name": "a", "platform": "android", "path": "a\nb", "source": "excluded" }] }""", "$.entries[0].path must be one line of text.")]
    [InlineData("""{ "version": 1, "entries": [{ "name": "a", "platform": "wsl", "path": "C:\\a", "source": "backup" }] }""", "$.entries[0].path")]
    [InlineData("""{ "version": 1, "entries": [{ ENTRY, "source": "backup", "check": " " }] }""", "$.entries[0].check must be one line of text.")]
    [InlineData("""{ "version": 1, "entries": [{ ENTRY, "source": "backup", "packages": {} }] }""", "$.entries[0].packages must have a package manager.")]
    [InlineData("""{ "version": 1, "entries": [{ ENTRY, "source": "backup", "packages": { "rpm": ["a"] } }] }""", "$.entries[0].packages has a package manager that is not supported.")]
    [InlineData("""{ "version": 1, "entries": [{ ENTRY, "source": "backup", "packages": { "apt": [] } }] }""", "$.entries[0].packages.apt must have an ID.")]
    [InlineData("""{ "version": 1, "entries": [{ ENTRY, "source": "backup", "packages": { "apt": null } }] }""", "$.entries[0].packages.apt must have an ID.")]
    [InlineData("""{ "version": 1, "entries": [{ ENTRY, "source": "backup", "packages": { "apt": ["a", " "] } }] }""", "$.entries[0].packages.apt[1] must be one line of text.")]
    [InlineData("""{ "version": 1, "entries": [{ ENTRY, "source": "backup", "packages": { "apt": ["a"], "apt": ["b"] } }] }""", "sharedkernel-backup-catalog.json is not valid")]
    [InlineData("""{ "version": 1, "entries": [{ ENTRY, "source": "backup", "packages": { "apt": ["a"] } }, { "name": "Other", "platform": "wsl", "path": "~/a", "source": "backup", "packages": { "apt": ["a"] } }] }""", "$.entries[1].packages.apt[0] belongs to another name already.")]
    [InlineData("""{ "version": 1, "entries": [{ ENTRY, "source": "backup", "absentOn": {} }] }""", "$.entries[0].absentOn must have a platform.")]
    [InlineData("""{ "version": 1, "entries": [{ ENTRY, "source": "backup", "absentOn": { "wsl": "a" } }] }""", "$.entries[0].absentOn must have only linux, windows, macos, or android.")]
    [InlineData("""{ "version": 1, "entries": [{ ENTRY, "source": "backup", "absentOn": { "macos": " " } }] }""", "$.entries[0].absentOn.macos must be one line of text.")]
    [InlineData("""{ "version": 1, "entries": [{ ENTRY, "source": "backup", "absentOn": { "macos": null } }] }""", "$.entries[0].absentOn.macos must be one line of text.")]
    [InlineData("""{ "version": 1, "entries": [{ ENTRY, "source": "backup", "absentOn": { "linux": "a" } }] }""", "$.entries[0].absentOn.linux contradicts an entry with the name.")]
    [InlineData("""{ "version": 1, "entries": [{ ENTRY, "source": "backup", "absentOn": { "windows": "a" } }], "reinstallOnly": [{ "name": "Notes", "packages": { "winget": ["a"] } }] }""", "$.reinstallOnly[0].name is absent on the platform, says absentOn of an entry with the name.")]
    [InlineData("""{ "version": 1, "entries": [], "reinstallOnly": [null] }""", "$.reinstallOnly[0].value")]
    [InlineData("""{ "version": 1, "entries": [], "reinstallOnly": [{ "name": "a" }] }""", "sharedkernel-backup-catalog.json is not valid at $.reinstallOnly[0]")]
    [InlineData("""{ "version": 1, "entries": [], "reinstallOnly": [{ "name": "", "packages": { "apt": ["a"] } }] }""", "$.reinstallOnly[0].name")]
    [InlineData("""{ "version": 1, "entries": [], "reinstallOnly": [{ "name": "a", "packages": { "pinned": ["a"] } }] }""", "$.reinstallOnly[0].platforms is required, because pinned does not say which platforms have the package.")]
    [InlineData("""{ "version": 1, "entries": [], "reinstallOnly": [{ "name": "a", "packages": { "apt": ["a"] }, "platforms": [] }] }""", "$.reinstallOnly[0].platforms must have a platform.")]
    [InlineData("""{ "version": 1, "entries": [], "reinstallOnly": [{ "name": "a", "packages": { "apt": ["a"] }, "platforms": ["bsd"] }] }""", "$.reinstallOnly[0].platforms[0] must be linux, wsl, windows, macos, or android.")]
    [InlineData("""{ "version": 1, "entries": [], "reinstallOnly": [{ "name": "a", "packages": { "apt": ["a"] }, "platforms": ["linux", "macos"] }] }""", "$.reinstallOnly[0].platforms[1] has none of the package managers.")]
    [InlineData("""{ "version": 1, "entries": [], "reinstallOnly": [{ "name": "a", "packages": { "apt": ["a"], "winget": ["a"] }, "platforms": ["linux"] }] }""", "$.reinstallOnly[0].packages.winget does not exist on the platforms.")]
    [InlineData("""{ "version": 1, "entries": [{ ENTRY, "source": "backup" }], "reinstallOnly": [{ "name": "Notes", "packages": { "apt": ["a"] } }] }""", "$.reinstallOnly[0].name is used more than once for the platform.")]
    [InlineData("""{ "version": 1, "entries": [], "reinstallOnly": [{ "name": "a", "packages": { "apt": ["a"] } }, { "name": "b", "packages": { "apt": ["a"] } }] }""", "$.reinstallOnly[1].packages.apt[0] belongs to another name already.")]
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

    [Theory]
    [InlineData("apt", "linux wsl")]
    [InlineData("flatpak", "linux wsl")]
    [InlineData("snap", "linux wsl")]
    [InlineData("brew", "macos")]
    [InlineData("brew_cask", "macos")]
    [InlineData("winget", "windows")]
    [InlineData("cargo", "linux wsl macos")]
    [InlineData("npm", "linux wsl macos")]
    [InlineData("android", "android")]
    [InlineData("pinned", "linux wsl macos windows")]
    public async Task A_package_manager_must_exist_on_the_platform_of_the_entry(string manager, string platforms)
    {
        // Arrange
        using CatalogScenario scenario = new();
        List<string> accepted = [];

        // Act
        foreach (var platform in (string[])["linux", "wsl", "macos", "windows", "android"])
        {
            scenario.Entries.Clear();
            scenario.Entries.Add($$"""{ "name": "App", "platform": "{{platform}}", "path": "{{(platform == "windows" ? @"C:\\app" : "/app")}}", "source": "declared", "packages": { "{{manager}}": ["app"] } }""");
            if (await CatalogScenario.RefusalOf(async () => await scenario.ReadCatalog()) is not { } refusal)
            {
                accepted.Add(platform);
            }
            else
            {
                refusal.ShouldContain($"$.entries[0].packages.{manager} does not exist on the platform.", StringComparison.Ordinal);
            }
        }

        // Assert
        string.Join(' ', accepted).ShouldBe(platforms);
    }

    [Fact]
    public async Task A_name_can_repeat_its_packages_and_be_only_reinstalled_on_another_platform()
    {
        // Arrange
        using CatalogScenario scenario = new();
        scenario.AddLinux("Editor two", "~/two", "backup", """, "check": "open it", "packages": { "cargo": ["editor"], "apt": ["editor"] } """);
        scenario.Entries.Add("""{ "name": "Editor two", "platform": "macos", "path": "~/two", "source": "excluded", "recovery": "sign in", "packages": { "cargo": ["editor"] } }""");
        scenario.Reinstalls.Add("""{ "name": "Editor two", "packages": { "winget": ["Example.Editor"], "pinned": ["editor"] }, "platforms": ["windows"] }""");

        // Act
        var catalog = await scenario.ReadCatalog();

        // Assert
        catalog.Entries.Count(static entry => entry.Name == "Editor two").ShouldBe(2);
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
