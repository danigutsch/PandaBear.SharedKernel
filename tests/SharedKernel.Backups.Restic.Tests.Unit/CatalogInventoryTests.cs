using System.Text;

namespace SharedKernel.Backups.Restic.Tests.Unit;

/// <summary>Tests the checks of the private inventory, and that nothing of it appears in a finding or a refusal.</summary>
[Trait(TestTraitNames.CapabilityName, "BackupCatalog")]
public sealed class CatalogInventoryTests : IDisposable
{
    private const string App = """ "entries": [{ "name": "Secret", "platform": "android", "path": "Secret", "source": "excluded", "recovery": "Use the Secret card.", "packages": { "android": ["https://app.example.invalid/Secret/"] } }] """;

    private readonly CatalogScenario _scenario = new();

    [Fact]
    public async Task Every_installed_package_that_no_name_claims_is_reported_by_its_position()
    {
        // Arrange
        _scenario.Installed = string.Empty;
        _scenario.AddLinux("Tool", "~/tool", "backup", """, "packages": { "apt": ["tool"] } """);
        _scenario.Reinstalls.Add("""{ "name": "Viewer", "packages": { "flatpak": ["org.example.Viewer"] } }""");
        _scenario.Inventory = App + """
            , "reinstallOnly": [{ "name": "Secret two", "packages": { "cargo": ["secret-two"] } }],
            "installed": { "apt": ["tool", "secret-apt"], "flatpak": ["org.example.Viewer"], "cargo": ["secret-two", "tool"],
              "android": ["https://APP.example.invalid/Secret", "https://app.example.invalid/secret"] }
            """;

        // Act
        var findings = await _scenario.Check();

        // Assert
        const string message = "No entry of the catalog or the inventory has it in packages.";
        findings.ShouldBe(
        [
            new BackupFinding("inventory installed.android[1]", BackupVerdict.Failed, message),
            new BackupFinding("inventory installed.apt[1]", BackupVerdict.Failed, message),
            new BackupFinding("inventory installed.cargo[1]", BackupVerdict.Failed, message),
        ]);
    }

    [Theory]
    [InlineData("Secret", "Use the SECRET VAULT.", "A recovery of an entry with this name needs the vault.")]
    [InlineData("Secret", null, "No entry with this name has recovery.")]
    [InlineData("Other", "Use the card.", "No entry with this name has recovery.")]
    [InlineData("Secret", "Use the card.", null)]
    public async Task A_factor_must_be_recovered_without_the_vault(string factor, string? recovery, string? message)
    {
        // Arrange
        _scenario.Inventory = $$"""
            "entries": [{ "name": "Secret", "platform": "android", "path": "Secret", "source": "declared", "declaration": "config/editor.json"{{(recovery is null ? "" : $", \"recovery\": \"{recovery}\"")}} }],
            "factors": ["{{factor}}"], "vaultTerms": ["vault"]
            """;

        // Act
        var findings = await _scenario.Check();

        // Assert
        findings.ShouldBe(
        [
            message is null
                ? new BackupFinding("catalog", BackupVerdict.Passed, "The catalog agrees with the declared backups. Installed packages compared: 1. Factors compared: 1. Seeding rows compared: 0.")
                : new BackupFinding("inventory factors[0]", BackupVerdict.Failed, message),
        ]);
    }

    [Theory]
    [InlineData("in the vault", BackupVerdict.Failed)]
    [InlineData("print the codes", BackupVerdict.Passed)]
    public async Task Every_recovery_of_a_factor_must_avoid_the_vault(string recovery, BackupVerdict verdict)
    {
        // Arrange
        _scenario.AddLinux("Secret", "~/secret", "backup", $", \"recovery\": \"{recovery}\"");
        _scenario.Entries.Add("""{ "name": "Secret", "platform": "macos", "path": "~/secret", "source": "declared", "declaration": "config/editor.json" }""");
        _scenario.Inventory = App + """, "factors": ["Secret"], "vaultTerms": ["vault"] """;

        // Act
        var findings = await _scenario.Check();

        // Assert
        findings.ShouldHaveSingleItem().Verdict.ShouldBe(verdict);
    }

    [Fact]
    public async Task Seeding_and_the_installed_apps_must_have_the_same_names()
    {
        // Arrange
        _scenario.Installed = string.Empty;
        _scenario.Inventory = App + """
            , "reinstallOnly": [{ "name": "Secret two", "packages": { "android": ["org.example.two"] } }, { "name": "Secret three", "packages": { "winget": ["Secret.Three"] } }],
            "installed": { "android": ["https://app.example.invalid/Secret", "org.example.two", "org.example.unclaimed"] },
            "seeding": [{ "name": "Secret", "source": "https://a.example.invalid", "method": "manual" },
              { "name": "Secret three", "source": "https://b.example.invalid", "method": "manual" },
              { "name": "Secret four", "source": "https://c.example.invalid", "method": "manual" }]
            """;

        // Act
        var findings = await _scenario.Check();

        // Assert
        findings.ShouldBe(
        [
            new BackupFinding("inventory installed.android[2]", BackupVerdict.Failed, "No entry of the catalog or the inventory has it in packages."),
            new BackupFinding("inventory installed.android[1]", BackupVerdict.Failed, "The name that has it in packages has no row in seeding."),
            new BackupFinding("inventory seeding[1]", BackupVerdict.Failed, "No entry with this name has an android package."),
            new BackupFinding("inventory seeding[2]", BackupVerdict.Failed, "No entry with this name has an android package."),
        ]);
    }

    [Theory]
    [InlineData("""{ "name": "Secret", "platform": "linux", "path": "~/notes/a", "source": "backup", "packages": { "cargo": ["secret"] } }""")]
    [InlineData("""{ "name": "Secret", "platform": "wsl", "path": "~/notes/a", "source": "backup", "packages": { "npm": ["secret"] } }""")]
    public async Task A_missing_platform_of_a_private_name_is_reported_by_its_position(string entry)
    {
        // Arrange
        _scenario.Inventory = $$""" "entries": [{{entry}}] """;

        // Act
        var findings = await _scenario.Check();

        // Assert
        findings.ShouldBe(
            [new BackupFinding("inventory entries[0]", BackupVerdict.Failed, "A package manager of the entry also reaches macos. The name needs an entry for it, or a reason in absentOn.")]);
    }

    [Theory]
    [InlineData("""{ "name": "Secret", "platform": "macos", "path": "~/a", "source": "excluded", "recovery": "a" }""", """ "macos": "a" """)]
    [InlineData("""{ "name": "Secret", "platform": "wsl", "path": "~/a", "source": "backup" }""", """ "linux": "a" """)]
    public async Task An_entry_of_the_inventory_for_an_absent_platform_is_refused(string entry, string reason)
    {
        // Arrange
        _scenario.Entries.Add($$"""{ "name": "Secret", "platform": "windows", "path": "C:\\a", "source": "backup", "absentOn": { {{reason}} } }""");
        _scenario.Inventory = $$""" "entries": [{{entry}}] """;

        // Act
        var refusal = await CatalogScenario.RefusalOf(async () => await _scenario.ReadCatalog());

        // Assert
        refusal.ShouldBe("inventory: $.entries[0].name is absent on the platform, says absentOn of an entry with the name.");
    }

    [Theory]
    [InlineData("linux", "~/.cache/secret", "backup", "", "An exclude leaves it out of the backup.")]
    [InlineData("linux", "/srv/secret", "backup", "", "No backup of the platform has a root that holds the path.")]
    [InlineData("wsl", "~/secret", "excluded", """, "recovery": "secret" """, "No exclude of the backup matches the path.")]
    [InlineData("macos", "~/secret", "excluded", "", "An excluded entry needs recovery.")]
    [InlineData("macos", "~/secret", "declared", "", "A declared entry needs declaration.")]
    [InlineData("macos", "~/secret", "declared", """, "declaration": "secret.json" """, "The declaration does not exist.")]
    public async Task An_entry_of_the_inventory_is_checked_like_one_of_the_catalog(string platform, string path, string source, string more, string message)
    {
        // Arrange
        _scenario.Inventory = $$"""
            "entries": [{ "name": "Secret", "platform": "{{platform}}", "path": "{{path}}", "source": "{{source}}"{{more}} }]
            """;

        // Act
        var findings = await _scenario.Check();

        // Assert
        findings.ShouldContain(new BackupFinding("inventory entries[0]", BackupVerdict.Failed, message));
        findings.Any(static finding => $"{finding.Name} {finding.Message}".Contains("secret", StringComparison.OrdinalIgnoreCase)).ShouldBeFalse();
    }

    [SymbolicLinkFact]
    public async Task A_private_declaration_behind_a_link_is_not_named()
    {
        // Arrange
        Directory.CreateSymbolicLink(Path.Join(_scenario.Root, "secret"), Path.Join(_scenario.Root, "config"));
        _scenario.Inventory = """ "entries": [{ "name": "Secret", "platform": "macos", "path": "~/secret", "source": "declared", "declaration": "secret/editor.json" }] """;

        // Act
        var findings = await _scenario.Check();

        // Assert
        findings.ShouldBe([new BackupFinding("inventory entries[0]", BackupVerdict.Failed, "The declaration is reached through a link.")]);
    }

    [Fact]
    public async Task An_entry_of_the_catalog_that_contradicts_the_inventory_does_not_tell_what_it_has()
    {
        // Arrange
        _scenario.Inventory = """
            "entries": [{ "name": "Secret", "platform": "linux", "path": "~/notes", "source": "declared", "declaration": "config/editor.json" },
              { "name": "Secret two", "platform": "linux", "path": "~/notes", "source": "declared", "declaration": "config/editor.json" }]
            """;

        // Act
        var findings = await _scenario.Check();

        // Assert
        findings.ShouldBe(
        [
            new BackupFinding("inventory entries[0]", BackupVerdict.Failed, "The entry contradicts another entry."),
            new BackupFinding("inventory entries[1]", BackupVerdict.Failed, "The entry contradicts another entry."),
        ]);
    }

    [Fact]
    public async Task A_private_directory_above_an_entry_of_the_catalog_is_the_one_that_is_reported()
    {
        // Arrange
        _scenario.Inventory = """
            "entries": [{ "name": "Secret", "platform": "linux", "path": "/home/example", "source": "excluded", "recovery": "Ask the owner." }]
            """;

        // Act
        var findings = await _scenario.Check();

        // Assert
        findings.ShouldContain(new BackupFinding("inventory entries[0]", BackupVerdict.Failed, "The entry contradicts another entry."));
        findings.ShouldNotContain(finding => finding.Name == "linux/Notes");
    }

    [Fact]
    public async Task A_private_entry_for_the_credential_file_is_reported_like_an_excluded_one()
    {
        // Arrange
        _scenario.Inventory = """ "entries": [{ "name": "Secret", "platform": "windows", "path": "C:\\Users\\example\\restic.env", "source": "backup" }] """;

        // Act
        var findings = await _scenario.Check();

        // Assert
        findings.ShouldBe([new BackupFinding("inventory entries[0]", BackupVerdict.Failed, "An exclude leaves it out of the backup.")]);
    }

    [Theory]
    [InlineData(""" "vaultTerms": ["a"] """)]
    [InlineData(""" "entries": [] """)]
    public async Task A_check_without_installed_packages_is_refused(string inventory)
    {
        // Arrange
        _scenario.Installed = string.Empty;
        _scenario.Inventory = inventory;

        // Act
        var refusal = await CatalogScenario.RefusalOf(_scenario.Check);

        // Assert
        refusal.ShouldBe("inventory: $.installed is required for a check.");
    }

    [Theory]
    [InlineData("tr\u00e9sor", "Look in the TRE\u0301SOR.")]
    [InlineData("tre\u0301sor", "Look in the TR\u00c9SOR.")]
    public async Task A_vault_term_is_found_in_every_unicode_form(string term, string recovery)
    {
        // Arrange
        _scenario.AddLinux("Secret", "~/secret", "backup", $", \"recovery\": \"{recovery}\"");
        _scenario.Inventory = $$""" "factors": ["Secret"], "vaultTerms": ["{{term}}"] """;

        // Act
        var findings = await _scenario.Check();

        // Assert
        findings.ShouldBe([new BackupFinding("inventory factors[0]", BackupVerdict.Failed, "A recovery of an entry with this name needs the vault.")]);
    }

    [Theory]
    [InlineData("tr\u00e9sor", "print it", "inventory: $.vaultTerms[0]")]
    [InlineData("vault", "tr\u00e9sor", "inventory: a recovery for $.factors[0]")]
    public async Task A_vault_term_that_cannot_be_compared_without_unicode_data_is_refused(string term, string recovery, string position)
    {
        // Arrange
        _scenario.HasUnicodeData = false;
        _scenario.AddLinux("Secret", "~/secret", "backup", $", \"recovery\": \"{recovery}\"");
        _scenario.Inventory = $$""" "factors": ["Secret"], "vaultTerms": ["{{term}}"] """;

        // Act
        var refusal = await CatalogScenario.RefusalOf(_scenario.Check);

        // Assert
        refusal.ShouldNotBeNull();
        refusal.ShouldStartWith(position + " has characters that are not ASCII", StringComparison.Ordinal);
        refusal.ShouldNotContain("sor", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_backup_entry_of_the_inventory_covers_a_proof()
    {
        // Arrange
        _scenario.Proofs = """{ "path": "letters/kept.txt" }""";
        _scenario.Inventory = """ "entries": [{ "name": "Secret", "platform": "wsl", "path": "~/letters", "source": "backup" }] """;

        // Act
        var findings = await _scenario.Check();

        // Assert
        findings.ShouldHaveSingleItem().Verdict.ShouldBe(BackupVerdict.Passed);
    }

    [Theory]
    [InlineData("""{ "platform": "linux", "path": "~/secret" }""", false, "needs the same home in every source")]
    [InlineData("""{ "platform": "windows", "path": "C:\\secret\\\uA7DC" }""", true, "has characters that cannot be compared as restic does.")]
    [InlineData("""{ "platform": "linux", "path": "/secret/caf\u00e9" }""", false, "has characters that are not ASCII")]
    [InlineData("""{ "platform": "linux", "path": "/home/example/.cache/\u00e9/\u00e9/\u00e9/\u00e9/\u00e9/\u00e9/\u00e9" }""", true, "has more than 64 Unicode forms")]
    public async Task A_private_path_that_cannot_be_compared_is_refused_by_its_position(string entry, bool hasUnicodeData, string message)
    {
        // Arrange
        ArgumentNullException.ThrowIfNull(entry);
        if (!hasUnicodeData)
        {
            _scenario.MoreSources = """, { "name": "other", "environmentFile": "~/other.env", "root": "/srv" }""";
            _scenario.Entries.RemoveRange(0, 3);
            _scenario.HasUnicodeData = false;
        }

        _scenario.Inventory = $$""" "entries": [{ "name": "Secret", "source": "excluded", "recovery": "Secret", {{entry[1..]}}] """;

        // Act
        var refusal = await CatalogScenario.RefusalOf(_scenario.Check);

        // Assert
        refusal.ShouldNotBeNull();
        refusal.ShouldStartWith("inventory: $.entries[0].path", StringComparison.Ordinal);
        refusal.ShouldContain(message, StringComparison.Ordinal);
        refusal.ShouldNotContain("secret", StringComparison.OrdinalIgnoreCase);
        refusal.ShouldNotContain("caf", StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData(""" "Secret": 1 """, "inventory is not valid at line 1, byte ")]
    [InlineData(""" "installed": { "Secret": 1 } """, "inventory is not valid at line 1, byte ")]
    [InlineData(""" "factors": ["Secret" """, "inventory is not valid at line 1, byte ")]
    [InlineData(""" "factors": ["a"], "factors": ["Secret"] """, "inventory is not valid at line 1, byte ")]
    [InlineData(""" "installed": { "apt": ["a"], "apt": ["Secret"] } """, "inventory is not valid at line 1, byte ")]
    [InlineData(""" "installed": { "Secret": ["a"] } """, "inventory: $.installed has a package manager that is not supported.")]
    [InlineData(""" "installed": { "apt": [] } """, "inventory: $.installed.apt must have an ID.")]
    [InlineData(""" "installed": { "apt": ["Secret", null] } """, "inventory: $.installed.apt[1] value must not be null.")]
    [InlineData(""" "entries": [{ "name": "Notes", "platform": "linux", "path": "~/Secret", "source": "backup" }] """, "inventory: $.entries[0].name is used more than once for the platform.")]
    [InlineData(""" "reinstallOnly": [{ "name": "Notes", "packages": { "winget": ["Secret"] } }] """, "inventory: $.reinstallOnly[0].name is used more than once for the platform.")]
    [InlineData(""" "reinstallOnly": [{ "name": "Secret", "packages": { "npm": ["public"] } }] """, "inventory: $.reinstallOnly[0].packages.npm[0] belongs to another name already.")]
    [InlineData(""" "factors": ["Secret"] """, "inventory: $.vaultTerms is required with factors.")]
    [InlineData(""" "factors": ["Secret"], "vaultTerms": [] """, "inventory: $.vaultTerms is required with factors.")]
    [InlineData(""" "factors": ["Secret"], "vaultTerms": [" "] """, "inventory: $.vaultTerms[0] must be one line of text.")]
    [InlineData(""" "factors": ["Secret"], "vaultTerms": [" Secret"] """, "inventory: $.vaultTerms[0] must not start or end with white space.")]
    [InlineData(""" "factors": ["Secret"], "vaultTerms": ["a", "Secret\u00a0"] """, "inventory: $.vaultTerms[1] must not start or end with white space.")]
    [InlineData(""" "factors": [], "vaultTerms": ["Secret"] """, "inventory: $.factors must have a name.")]
    [InlineData(""" "installed": {} """, "inventory: $.installed must have a package manager.")]
    [InlineData(""" "factors": ["Secret", ""], "vaultTerms": ["a"] """, "inventory: $.factors[1] must be one line of text.")]
    [InlineData(""" "seeding": [{ "name": "", "source": "https://Secret.example.invalid", "method": "server" }] """, "inventory: $.seeding[0].name")]
    [InlineData(""" "seeding": [{ "name": "Secret", "source": "http://Secret.example.invalid", "method": "server" }] """, "inventory: $.seeding[0].source must be an absolute https address without user information.")]
    [InlineData(""" "seeding": [{ "name": "Secret", "source": "https://Secret@example.invalid", "method": "server" }] """, "inventory: $.seeding[0].source")]
    [InlineData(""" "seeding": [{ "name": "Secret", "source": "Secret", "method": "server" }] """, "inventory: $.seeding[0].source")]
    [InlineData(""" "seeding": [{ "name": "Secret", "source": "https://a.example.invalid", "method": "Secret" }] """, "inventory: $.seeding[0].method must be server, artifact, or manual.")]
    [InlineData(""" "seeding": [{ "name": "Secret", "source": "https://a.example.invalid", "method": "manual", "note": "" }] """, "inventory: $.seeding[0].note must be one line of text.")]
    [InlineData(""" "seeding": [{ "name": "Secret", "source": "https://a.example.invalid", "method": "manual" }, { "name": "Secret", "source": "https://b.example.invalid", "method": "manual" }] """, "inventory: $.seeding[1].name is used more than once.")]
    [InlineData(""" "seeding": [{ "name": "Secret", "source": "https://a.example.invalid/x", "method": "manual" }, { "name": "Other", "source": "https://A.example.invalid/x/", "method": "manual" }] """, "inventory: $.seeding[1].source is used more than once.")]
    [InlineData(""" "entries": [{ "name": "a", "platform": "macos", "path": "~/a", "source": "excluded", "absentOn": { "Secret": "a" } }] """, "inventory: $.entries[0].absentOn must have only linux, windows, macos, or android.")]
    public async Task An_invalid_inventory_is_refused_without_its_content(string inventory, string expected)
    {
        // Arrange
        _scenario.Reinstalls.Add("""{ "name": "Public", "packages": { "npm": ["public"] } }""");
        _scenario.Inventory = inventory;

        // Act
        var refusal = await CatalogScenario.RefusalOf(async () => await _scenario.ReadCatalog());

        // Assert
        refusal.ShouldNotBeNull();
        refusal.ShouldStartWith(expected, StringComparison.Ordinal);
        refusal.ShouldNotContain("Secret", StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData("null", 0, "inventory must contain a JSON object.")]
    [InlineData("{ \"version\": 2 }", 0, "inventory: $.version must be 1.")]
    [InlineData("{ \"version\": 1 }", 1024 * 1024, "inventory is larger than 1 MiB.")]
    public async Task Another_document_than_an_inventory_is_refused(string json, int padding, string expected)
    {
        // Arrange
        var catalog = await _scenario.ReadCatalog();
        using MemoryStream inventory = new(Encoding.UTF8.GetBytes(json + new string(' ', padding)));

        // Act
        var refusal = await CatalogScenario.RefusalOf(async () => await catalog.AddInventory(inventory, TestContext.Current.CancellationToken));

        // Assert
        refusal.ShouldBe(expected);
    }

    [Fact]
    public async Task An_entry_is_described_with_its_check_and_packages()
    {
        // Arrange
        _scenario.AddLinux("Tool", "~/tool", "backup", """, "check": "open it", "packages": { "apt": ["tool", "tool-data"], "npm": ["tool"] }, "absentOn": { "windows": "not used", "macos": "no Mac" } """);
        var catalog = await _scenario.ReadCatalog();

        // Act
        var properties = catalog.Describe("wsl", "Tool");

        // Assert
        properties.Select(static property => $"{property.Key}={property.Value}").ShouldBe(
            ["name=Tool", "platform=linux", "path=~/tool", "source=backup", "check=open it", "packages.apt=tool, tool-data", "packages.npm=tool", "absentOn.macos=no Mac", "absentOn.windows=not used"]);
    }

    [Fact]
    public async Task An_entry_of_wsl_is_preferred_to_that_of_linux()
    {
        // Arrange
        _scenario.AddLinux("Tool", "~/tool", "backup");
        _scenario.Inventory = """ "entries": [{ "name": "Tool", "platform": "wsl", "path": "~/other", "source": "backup" }] """;
        var catalog = await _scenario.ReadCatalog();

        // Act
        var properties = catalog.Describe("wsl", "Tool");

        // Assert
        properties.ShouldContain(new KeyValuePair<string, string>("path", "~/other"));
    }

    [Theory]
    [InlineData("windows", "pinned=viewer-1 winget=Example.Viewer")]
    [InlineData("linux", "npm=viewer pinned=viewer-1")]
    [InlineData("wsl", "npm=viewer pinned=viewer-1")]
    [InlineData("macos", null)]
    public async Task A_name_that_is_only_reinstalled_has_the_packages_of_the_platform(string platform, string? packages)
    {
        // Arrange
        _scenario.Reinstalls.Add("""{ "name": "Viewer", "packages": { "npm": ["viewer"], "winget": ["Example.Viewer"], "pinned": ["viewer-1"] }, "platforms": ["windows", "linux"] }""");
        var catalog = await _scenario.ReadCatalog();

        // Act
        var properties = catalog.Describe(platform, "Viewer");

        // Assert
        string.Join(' ', properties.Where(static property => property.Key.StartsWith("packages.", StringComparison.Ordinal)).Select(static property => $"{property.Key[9..]}={property.Value}"))
            .ShouldBe(packages ?? string.Empty);
        properties.Contains(new KeyValuePair<string, string>("recovery", "Reinstall the package. It has no settings to recover.")).ShouldBe(packages is not null);
    }

    [Fact]
    public async Task A_name_of_the_inventory_is_described_with_its_seeding()
    {
        // Arrange
        _scenario.Inventory = App + """
            , "seeding": [{ "name": "Other", "source": "https://b.example.invalid", "method": "manual" },
              { "name": "Secret", "source": "https://a.example.invalid", "method": "artifact", "note": "take the first file" }]
            """;
        var catalog = await _scenario.ReadCatalog();

        // Act
        var properties = catalog.Describe("android", "Secret");

        // Assert
        properties.Select(static property => $"{property.Key}={property.Value}").ShouldBe(
        [
            "name=Secret", "platform=android", "path=Secret", "source=excluded", "recovery=Use the Secret card.", "packages.android=https://app.example.invalid/Secret/",
            "seeding.source=https://a.example.invalid", "seeding.method=artifact", "seeding.note=take the first file",
        ]);
        catalog.Describe("android", "Other").ShouldBeEmpty();
    }

    /// <inheritdoc />
    public void Dispose() => _scenario.Dispose();
}
