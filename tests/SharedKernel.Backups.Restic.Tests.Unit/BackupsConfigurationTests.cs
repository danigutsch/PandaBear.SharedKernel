namespace SharedKernel.Backups.Restic.Tests.Unit;

/// <summary>Tests what the configuration accepts.</summary>
[Trait(TestTraitNames.CapabilityName, "BackupsConfiguration")]
public sealed class BackupsConfigurationTests : IDisposable
{
    private const string Restic = """ "restic": { "path": "~/bin/restic", "sha256": "0000000000000000000000000000000000000000000000000000000000000000" } """;
    private const string Source = """ "name": "home", "environmentFile": "~/restic.env", "root": "~" """;
    private const string Vault = """ "vault": { "program": "/usr/bin/vault" } """;

    private readonly ConfigurationRepository _repository = new();

    [Fact]
    public async Task A_minimal_configuration_has_the_documented_defaults()
    {
        // Act
        var configuration = await _repository.Read($$"""{ "version": 1, {{Restic}}, "sources": [{ {{Source}} }], "fleet": { "inventory": "a/b.sops.json", "server": "https://backup.example.invalid", "ageIdentityFile": "/keys/age.txt", {{Vault}} } }""");

        // Assert
        configuration.MaxAgeDays.ShouldBe(3);
        configuration.Sources.ShouldHaveSingleItem().ShouldBe(new BackupSourceDeclaration("home", "~/restic.env", "~"));
        configuration.Fleet.ShouldBe(new FleetDeclaration("a/b.sops.json", Vault: new VaultDeclaration("/usr/bin/vault", "password", "password"), AgeIdentityFile: "/keys/age.txt", Server: "https://backup.example.invalid"));
    }

    [Fact]
    public async Task A_plain_inventory_needs_no_age_identity()
    {
        // Act
        var configuration = await _repository.Read($$"""{ "version": 1, {{Restic}}, "fleet": { "inventory": "config/fleet.json", "server": "https://backup.example.invalid/base", {{Vault}} } }""");

        // Assert
        configuration.Fleet.ShouldBe(new FleetDeclaration("config/fleet.json", Vault: new VaultDeclaration("/usr/bin/vault"), Server: "https://backup.example.invalid/base"));
    }

    [Fact]
    public async Task A_configuration_without_sections_is_valid()
    {
        // Act
        var configuration = await _repository.Read("""{ "version": 1 }""");

        // Assert
        configuration.Restic.ShouldBeNull();
        configuration.Sources.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_report_section_needs_only_a_path()
    {
        // Act
        var configuration = await _repository.Read("""{ "version": 1, "report": { "path": "/reports/last-run.json" } }""");

        // Assert
        var report = configuration.Report.ShouldNotBeNull();
        report.Path.ShouldBe("/reports/last-run.json");
        report.MaxAgeDays.ShouldBeNull();
        report.NotifyAddress.ShouldBeNull();
        report.NotifyUser.ShouldBeNull();
    }

    [Theory]
    [InlineData("""{ "version": 1, "report": { "path": "" } }""", "$.report.path")]
    [InlineData("""{ "version": 1, "report": { "path": "/a", "maxAgeDays": 0 } }""", "$.report.maxAgeDays")]
    [InlineData("""{ "version": 1, "report": { "path": "/a", "maxAgeDays": 36501 } }""", "$.report.maxAgeDays")]
    [InlineData("""{ "version": 2 }""", "$.version")]
    [InlineData("""{ "version": 1, "maxAgeDays": 0 }""", "$.maxAgeDays")]
    [InlineData("""{ "version": 1, "maxAgeDays": 36501 }""", "$.maxAgeDays")]
    [InlineData("""{ "version": 1, "sources": [{ SOURCE }] }""", "$.restic is required")]
    [InlineData("""{ "version": 1, "fleet": { "inventory": "a.sops.json", "ageIdentityFile": "~/a", "server": "https://backup.example.invalid", VAULT } }""", "$.restic is required")]
    [InlineData("""{ "version": 1, "restic": { "path": "bin/restic", "sha256": "00" } }""", "$.restic.path")]
    [InlineData("""{ "version": 1, "restic": { "path": "~/../restic", "sha256": "00" } }""", "$.restic.path")]
    [InlineData("""{ "version": 1, "restic": { "path": "~/restic", "sha256": "00" } }""", "$.restic.sha256")]
    [InlineData("""{ "version": 1, "restic": { "path": "~/restic", "sha256": "0000000000000000000000000000000000000000000000000000000000000000", "certificateAuthority": "a" } }""", "$.restic.certificateAuthority")]
    [InlineData("""{ "version": 1, RESTIC, "sources": [null] }""", "$.sources[0].value")]
    [InlineData("""{ "version": 1, RESTIC, "sources": [{ SOURCE }, { SOURCE }] }""", "$.sources[1].name")]
    [InlineData("""{ "version": 1, RESTIC, "sources": [{ "name": "a b", "environmentFile": "~/a", "root": "~" }] }""", "$.sources[0].name")]
    [InlineData("""{ "version": 1, RESTIC, "sources": [{ "name": "a", "environmentFile": "a", "root": "~" }] }""", "$.sources[0].environmentFile")]
    [InlineData("""{ "version": 1, RESTIC, "sources": [{ "name": "a", "environmentFile": "~/a", "root": "~/a*" }] }""", "$.sources[0].root")]
    [InlineData("""{ "version": 1, RESTIC, "sources": [{ SOURCE, "maxAgeDays": 0 }] }""", "$.sources[0].maxAgeDays")]
    [InlineData("""{ "version": 1, RESTIC, "sources": [{ SOURCE, "proofs": [null] }] }""", "$.sources[0].proofs[0].value")]
    [InlineData("""{ "version": 1, RESTIC, "sources": [{ SOURCE, "proofs": [{ "path": "../a" }] }] }""", "$.sources[0].proofs[0].path")]
    [InlineData("""{ "version": 1, RESTIC, "sources": [{ SOURCE, "proofs": [{ "path": "a[b]" }] }] }""", "$.sources[0].proofs[0].path")]
    [InlineData("""{ "version": 1, RESTIC, "sources": [{ SOURCE, "proofs": [{ "path": "a" }, { "path": "a" }] }] }""", "$.sources[0].proofs[1].path")]
    [InlineData("""{ "version": 1, RESTIC, "sources": [{ SOURCE, "proofs": [{ "path": "a", "sha256": "00" }] }] }""", "$.sources[0].proofs[0].sha256")]
    [InlineData("""{ "version": 1, RESTIC, "sources": [{ SOURCE, "proofs": [{ "path": "a", "syncthingDevice": "AAAAAAA" }] }] }""", "$.sources[0].proofs[0].syncthingDevice")]
    [InlineData("""{ "version": 1, RESTIC, "sources": [{ SOURCE, "proofs": [{ "path": "a", "sha256": "00", "syncthingDevice": "A" }] }] }""", "exclude each other")]
    [InlineData("""{ "version": 1, RESTIC, "sources": [{ SOURCE, "proofs": [{ "path": "a", "sha256": "00", "equalsFile": "a" }] }] }""", "exclude each other")]
    [InlineData("""{ "version": 1, RESTIC, "sources": [{ SOURCE, "proofs": [{ "path": "a", "content": "toml" }] }] }""", "$.sources[0].proofs[0].content")]
    [InlineData("""{ "version": 1, RESTIC, "sources": [{ SOURCE, "proofs": [{ "path": "a", "content": "json", "reader": "zoxide" }] }] }""", "exclude each other")]
    [InlineData("""{ "version": 1, RESTIC, "sources": [{ SOURCE, "proofs": [{ "path": "a", "member": "a" }] }] }""", "$.sources[0].proofs[0].member needs content")]
    [InlineData("""{ "version": 1, RESTIC, "sources": [{ SOURCE, "proofs": [{ "path": "a", "content": "json", "member": "" }] }] }""", "$.sources[0].proofs[0].member must")]
    [InlineData("""{ "version": 1, RESTIC, "sources": [{ SOURCE, "proofs": [{ "path": "a", "content": "json", "member": "a//b" }] }] }""", "$.sources[0].proofs[0].member must")]
    [InlineData("""{ "version": 1, RESTIC, "sources": [{ SOURCE, "proofs": [{ "path": "a", "content": "json", "member": "/a" }] }] }""", "$.sources[0].proofs[0].member must")]
    [InlineData("""{ "version": 1, RESTIC, "sources": [{ SOURCE, "proofs": [{ "path": "a", "content": "json", "member": "a/a/a/a/a/a/a/a/a/a/a/a/a/a/a/a/a" }] }] }""", "$.sources[0].proofs[0].member must")]
    [InlineData("""{ "version": 1, RESTIC, "sources": [{ SOURCE, "proofs": [{ "path": "a", "content": "xml", "member": "@id" }] }] }""", "$.sources[0].proofs[0].member must")]
    [InlineData("""{ "version": 1, RESTIC, "sources": [{ SOURCE, "proofs": [{ "path": "a", "content": "xml", "member": "a/@id/b" }] }] }""", "$.sources[0].proofs[0].member must")]
    [InlineData("""{ "version": 1, RESTIC, "sources": [{ SOURCE, "proofs": [{ "path": "a", "content": "xml", "member": "a/@" }] }] }""", "$.sources[0].proofs[0].member must")]
    [InlineData("""{ "version": 1, RESTIC, "sources": [{ SOURCE, "proofs": [{ "path": "a", "content": "xml", "member": "a/@*" }] }] }""", "$.sources[0].proofs[0].member must")]
    [InlineData("""{ "version": 1, RESTIC, "sources": [{ SOURCE, "proofs": [{ "path": "a", "content": "json", "memberOrigin": "https://git.example.invalid" }] }] }""", "$.sources[0].proofs[0].memberOrigin needs member")]
    [InlineData("""{ "version": 1, RESTIC, "sources": [{ SOURCE, "proofs": [{ "path": "a", "content": "json", "member": "a", "memberOrigin": "http://git.example.invalid" }] }] }""", "$.sources[0].proofs[0].memberOrigin must")]
    [InlineData("""{ "version": 1, RESTIC, "sources": [{ SOURCE, "proofs": [{ "path": "a", "content": "json", "member": "a", "memberOrigin": "https://git.example.invalid/path" }] }] }""", "$.sources[0].proofs[0].memberOrigin must")]
    [InlineData("""{ "version": 1, RESTIC, "sources": [{ SOURCE, "proofs": [{ "path": "a", "content": "json", "member": "a", "memberOrigin": "https://user@git.example.invalid" }] }] }""", "$.sources[0].proofs[0].memberOrigin must")]
    [InlineData("""{ "version": 1, RESTIC, "sources": [{ SOURCE, "proofs": [{ "path": "a", "equalsFileRequired": false }] }] }""", "$.sources[0].proofs[0].equalsFileRequired needs equalsFile")]
    [InlineData("""{ "version": 1, RESTIC, "sources": [{ SOURCE, "proofs": [{ "path": "a", "syncthingKey": "b" }] }] }""", "$.sources[0].proofs[0].syncthingKey needs syncthingDevice")]
    [InlineData("""{ "version": 1, RESTIC, "sources": [{ SOURCE, "proofs": [{ "path": "a", "syncthingDevice": "DEVICE", "syncthingKey": "../b" }] }] }""", "$.sources[0].proofs[0].syncthingKey must")]
    [InlineData("""{ "version": 1, RESTIC, "sources": [{ SOURCE, "proofs": [{ "path": "a", "syncthingDevice": "DEVICE", "syncthingKey": "b*" }] }] }""", "$.sources[0].proofs[0].syncthingKey must")]
    [InlineData("""{ "version": 1, RESTIC, "sources": [{ SOURCE, "proofs": [{ "path": "a", "syncthingDevice": "DEVICE", "syncthingKey": "a" }] }] }""", "$.sources[0].proofs[0].syncthingKey must")]
    [InlineData("""{ "version": 1, RESTIC, "sources": [{ SOURCE, "proofs": [{ "path": "a", "content": "json", "memberEquals": "b" }] }] }""", "$.sources[0].proofs[0].memberEquals needs member")]
    [InlineData("""{ "version": 1, RESTIC, "sources": [{ SOURCE, "proofs": [{ "path": "a", "content": "json", "member": "a", "memberEquals": " " }] }] }""", "$.sources[0].proofs[0].memberEquals must")]
    [InlineData("""{ "version": 1, RESTIC, "sources": [{ SOURCE, "proofs": [{ "path": "a", "content": "json", "member": "a", "memberEquals": "a\nb" }] }] }""", "$.sources[0].proofs[0].memberEquals must")]
    [InlineData("""{ "version": 1, RESTIC, "sources": [{ SOURCE, "proofs": [{ "path": "a", "content": "json", "member": "a", "memberEquals": "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa" }] }] }""", "$.sources[0].proofs[0].memberEquals must")]
    [InlineData("""{ "version": 1, RESTIC, "sources": [{ SOURCE, "proofs": [{ "path": "a", "content": "json", "member": "a", "memberEquals": "b", "memberOrigin": "https://git.example.invalid" }] }] }""", "memberOrigin and memberEquals exclude each other")]
    [InlineData("""{ "version": 1, RESTIC, "sources": [{ SOURCE, "proofs": [{ "path": "org.example.aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa", "reader": "flatpak-override" }] }] }""", "$.sources[0].proofs[0].path must end with an application ID")]
    [InlineData("""{ "version": 1, RESTIC, "sources": [{ SOURCE, "proofs": [{ "path": "a", "reader": "cat" }] }] }""", "$.sources[0].proofs[0].reader must")]
    [InlineData("""{ "version": 1, RESTIC, "sources": [{ SOURCE, "proofs": [{ "path": "a", "reader": "flatpak-override" }] }] }""", "$.sources[0].proofs[0].path must end with an application ID")]
    [InlineData("""{ "version": 1, RESTIC, "sources": [{ SOURCE, "proofs": [{ "path": "b/org.example", "reader": "flatpak-override" }] }] }""", "$.sources[0].proofs[0].path must end with an application ID")]
    [InlineData("""{ "version": 1, RESTIC, "sources": [{ SOURCE, "proofs": [{ "path": "b/org.1example.App", "reader": "flatpak-override" }] }] }""", "$.sources[0].proofs[0].path must end with an application ID")]
    [InlineData("""{ "version": 1, RESTIC, "sources": [{ SOURCE, "proofs": [{ "path": "b/org.ex-ample.App", "reader": "flatpak-override" }] }] }""", "$.sources[0].proofs[0].path must end with an application ID")]
    [InlineData("""{ "version": 1, RESTIC, "sources": [{ SOURCE, "proofs": [{ "path": "b/org..App", "reader": "flatpak-override" }] }] }""", "$.sources[0].proofs[0].path must end with an application ID")]
    [InlineData("""{ "version": 1, RESTIC, "sources": [{ SOURCE, "proofs": [{ "path": "b/org.example.App.", "reader": "flatpak-override" }] }] }""", "$.sources[0].proofs[0].path must end with an application ID")]
    [InlineData("""{ "version": 1, RESTIC, "sources": [{ SOURCE, "proofs": [{ "path": "b/org.example.-App", "reader": "flatpak-override" }] }] }""", "$.sources[0].proofs[0].path must end with an application ID")]
    [InlineData("""{ "version": 1, RESTIC, "sources": [{ SOURCE, "proofs": [{ "path": "b/org.example.A pp", "reader": "flatpak-override" }] }] }""", "$.sources[0].proofs[0].path must end with an application ID")]
    [InlineData("""{ "version": 1, RESTIC, "sources": [{ SOURCE, "proofs": [{ "path": "a", "equalsFile": "../a" }] }] }""", "$.sources[0].proofs[0].equalsFile")]
    [InlineData("""{ "version": 1, RESTIC, "sources": [{ SOURCE, "excludeFile": "/etc/excludes" }] }""", "$.sources[0].excludeFile")]
    [InlineData("""{ "version": 1, RESTIC, "sources": [{ SOURCE, "home": "~/a" }] }""", "$.sources[0].home")]
    [InlineData("""{ "version": 1, RESTIC, "sources": [{ SOURCE, "home": "/home/a[b" }] }""", "$.sources[0].home")]
    [InlineData("""{ "version": 1, RESTIC, "sources": [{ SOURCE, "home": "/home/a*b" }] }""", "$.sources[0].home")]
    [InlineData("""{ "version": 1, RESTIC, "sources": [{ SOURCE, "home": "/home/a?b" }] }""", "$.sources[0].home")]
    [InlineData("""{ "version": 1, RESTIC, "sources": [{ SOURCE, "home": "/home/a\\b" }] }""", "$.sources[0].home")]
    [InlineData("""{ "version": 1, RESTIC, "sources": [{ SOURCE, "home": "/home/a$b" }] }""", "$.sources[0].home")]
    [InlineData("""{ "version": 1, RESTIC, "sources": [{ SOURCE, "home": "C:\\Users\\example" }] }""", "$.sources[0].home")]
    [InlineData("""{ "version": 1, RESTIC, "sources": [{ SOURCE, "home": "/home/../a" }] }""", "$.sources[0].home")]
    [InlineData("""{ "version": 1, RESTIC, "fleet": { "inventory": "a.sops.yaml", "ageIdentityFile": "~/a", "server": "https://backup.example.invalid", VAULT } }""", "$.fleet.inventory")]
    [InlineData("""{ "version": 1, RESTIC, "fleet": { "inventory": "a.sops.json", "ageIdentityFile": "a", "server": "https://backup.example.invalid", VAULT } }""", "$.fleet.ageIdentityFile")]
    [InlineData("""{ "version": 1, RESTIC, "fleet": { "inventory": "a.sops.json", "ageIdentityFile": "~/a", "server": "https://backup.example.invalid", "vault": { "program": "bin/vault" } } }""", "$.fleet.vault.program")]
    [InlineData("""{ "version": 1, RESTIC, "fleet": { "inventory": "a.sops.json", "ageIdentityFile": "~/a", "server": "https://backup.example.invalid", "vault": { "program": "vault" } } }""", "$.fleet.vault.program must be an absolute path")]
    [InlineData("""{ "version": 1, RESTIC, "fleet": { "inventory": "a.sops.json", "ageIdentityFile": "~/a", "server": "https://backup.example.invalid", "vault": { "program": "~/bin/vault" } } }""", "$.fleet.vault.program")]
    [InlineData("""{ "version": 1, RESTIC, "fleet": { "inventory": "a.sops.json", "ageIdentityFile": "~/a", "server": "https://backup.example.invalid", "vault": { "program": "/usr/bin/vault", "accountPasswordField": "-f" } } }""", "$.fleet.vault.accountPasswordField")]
    [InlineData("""{ "version": 1, RESTIC, "fleet": { "inventory": "a.sops.json", "ageIdentityFile": "~/a", "server": "https://backup.example.invalid", "vault": { "program": "/usr/bin/vault", "repositoryPasswordField": "" } } }""", "$.fleet.vault.repositoryPasswordField")]
    [InlineData("""{ "version": 1, RESTIC, "fleet": { "inventory": "a.sops.json", "ageIdentityFile": "~/a", "server": "https://backup.example.invalid", VAULT, "proofs": [null] } }""", "$.fleet.proofs[0].value")]
    [InlineData("""{ "version": 1, RESTIC, "fleet": { "inventory": "a.sops.json", "ageIdentityFile": "~/a", "server": "https://backup.example.invalid", VAULT, "proofs": [{ "machine": "", "root": "/a", "proofs": [{ "path": "a" }] }] } }""", "$.fleet.proofs[0].machine")]
    [InlineData("""{ "version": 1, RESTIC, "fleet": { "inventory": "a.sops.json", "ageIdentityFile": "~/a", "server": "https://backup.example.invalid", VAULT, "proofs": [{ "machine": "a", "root": "a", "proofs": [{ "path": "a" }] }] } }""", "$.fleet.proofs[0].root")]
    [InlineData("""{ "version": 1, RESTIC, "fleet": { "inventory": "a.sops.json", "ageIdentityFile": "~/a", "server": "https://backup.example.invalid", VAULT, "proofs": [{ "machine": "a", "root": "/a", "proofs": [] }] } }""", "$.fleet.proofs[0].proofs")]
    [InlineData("""{ "version": 1, RESTIC, "fleet": { "inventory": "a.sops.json", "ageIdentityFile": "~/a", "server": "https://backup.example.invalid", VAULT, "proofs": [{ "machine": "a", "root": "/a", "proofs": [{ "path": "a" }] }, { "machine": "a", "root": "/a", "proofs": [{ "path": "a" }] }] } }""", "$.fleet.proofs[1].machine")]
    [InlineData("""{ "version": 1, RESTIC, "fleet": { "inventory": "a.sops.json", "ageIdentityFile": "~/a", VAULT } }""", "is not valid at $.fleet")]
    [InlineData("""{ "version": 1, RESTIC, "fleet": { "inventory": "a.json", VAULT } }""", "is not valid at $.fleet")]
    [InlineData("""{ "version": 1, RESTIC, "fleet": { "inventory": "a.json", "server": null, VAULT } }""", "is not valid at $.fleet")]
    [InlineData("""{ "version": 1, RESTIC, "fleet": { "inventory": "a.json", "server": "http://backup.example.invalid", VAULT } }""", "$.fleet.server must be")]
    [InlineData("""{ "version": 1, RESTIC, "fleet": { "inventory": "a.json", "server": "https://user@backup.example.invalid", VAULT } }""", "$.fleet.server must be")]
    [InlineData("""{ "version": 1, RESTIC, "fleet": { "inventory": "a.json", "server": "https://backup.example.invalid/a/../b", VAULT } }""", "$.fleet.server must be")]
    [InlineData("""{ "version": 1, RESTIC, "fleet": { "inventory": "a.sops.json", "ageIdentityFile": "~/a", "server": "", VAULT } }""", "$.fleet.server must be")]
    [InlineData("""{ "version": 1, RESTIC, "fleet": { "inventory": "/a.json", "server": "https://backup.example.invalid", VAULT } }""", "$.fleet.inventory must be")]
    [InlineData("""{ "version": 1, RESTIC, "fleet": { "inventory": "../a.json", "server": "https://backup.example.invalid", VAULT } }""", "$.fleet.inventory must be")]
    [InlineData("""{ "version": 1, RESTIC, "fleet": { "inventory": "a.yaml", "server": "https://backup.example.invalid", VAULT } }""", "$.fleet.inventory must be")]
    [InlineData("""{ "version": 1, RESTIC, "fleet": { "inventory": "a\nb.json", "server": "https://backup.example.invalid", VAULT } }""", "$.fleet.inventory must be")]
    [InlineData("""{ "version": 1, RESTIC, "fleet": { "inventory": "a.sops.json", "server": "https://backup.example.invalid", VAULT } }""", "$.fleet.ageIdentityFile is required")]
    [InlineData("""{ "version": 1, RESTIC, "fleet": { "inventory": "a.json", "ageIdentityFile": "~/a", "server": "https://backup.example.invalid", VAULT } }""", "a plain file has no ageIdentityFile")]
    [InlineData("""{ "version": 1, "unknown": 1 }""", "sharedkernel-backups.json")]
    public async Task An_invalid_configuration_names_the_problem(string json, string expected)
    {
        // Arrange
        ArgumentNullException.ThrowIfNull(json);
        var content = json.Replace("RESTIC", Restic, StringComparison.Ordinal).Replace("SOURCE", Source, StringComparison.Ordinal).Replace("VAULT", Vault, StringComparison.Ordinal)
            .Replace("DEVICE", TestCertificate.Create().Device, StringComparison.Ordinal);

        // Act
        var read = async () => await _repository.Read(content);

        // Assert
        var exception = await read.ShouldThrow<InvalidOperationException>();
        exception.Message.ShouldContain(expected, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(""" "content": "xml", "member": "configuration/device/@id" """)]
    [InlineData(""" "content": "yaml", "member": "logins/*/url", "memberOrigin": "https://git.example.invalid/" """)]
    [InlineData(""" "equalsFile": "a", "equalsFileRequired": false """)]
    [InlineData(""" "syncthingDevice": "DEVICE", "syncthingKey": "key.pem" """)]
    [InlineData(""" "reader": "nuget-sources" """)]
    [InlineData(""" "content": "xml", "member": "configuration/device/@id", "memberEquals": "DEVICE" """)]
    [InlineData(""" "reader": "flatpak-override" """)]
    public async Task The_expectations_of_a_proof_are_read(string expectation)
    {
        // Arrange
        ArgumentNullException.ThrowIfNull(expectation);
        var expected = expectation.Replace("DEVICE", TestCertificate.Create().Device, StringComparison.Ordinal);

        // Act
        var configuration = await _repository.Read($$"""{ "version": 1, {{Restic}}, "sources": [{ {{Source}}, "proofs": [{ "path": "apps/org.example_2.App-1", {{expected}} }] }] }""");

        // Assert
        configuration.Sources.ShouldHaveSingleItem().Proofs.ShouldNotBeNull().ShouldHaveSingleItem();
    }

    [Fact]
    public async Task An_application_ID_can_be_as_long_as_the_name_of_its_copy_allows()
    {
        // Arrange
        var path = "org.example." + new string('a', 205);

        // Act
        var configuration = await _repository.Read($$"""{ "version": 1, {{Restic}}, "sources": [{ {{Source}}, "proofs": [{ "path": "{{path}}", "reader": "flatpak-override" }] }] }""");

        // Assert
        configuration.Sources.ShouldHaveSingleItem().Proofs.ShouldNotBeNull().ShouldHaveSingleItem().Path.ShouldBe(path);
    }

    /// <inheritdoc />
    public void Dispose() => _repository.Dispose();
}
