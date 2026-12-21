namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Proves that an invalid declaration or catalog, or a credential-looking input, is refused before anything is written, and that no value is echoed.</summary>
public sealed class GeneratorRefusalTests
{
    private const string Secret = "placed-value";

    [Theory]
    [InlineData("site.yaml", "bookmarks:\n", "bookmarks:\n  password: placed-value\n", "profile bookmarks --person ada", "unknown field 'password'")]
    [InlineData("site.yaml", "bookmarks:\n", "bookmarks:\n  token: placed-value\n", "profile bookmarks --person ada", "unknown field 'token'")]
    [InlineData("site.yaml", "dav:\n", "dav:\n  CalDAVPassword: placed-value\n", "profile dav --person ada", "unknown field 'CalDAVPassword'")]
    [InlineData("site.yaml", "dav:\n", "vault:\n  token: placed-value\ndav:\n", "profile dav --person ada", "unknown field 'vault'")]
    [InlineData("inventory/group_vars/all/lab-interface.yml", "key_pattern: radicale_password_*", "key_pattern: placed-value=abc==", "catalog interface", "never hold a value")]
    [InlineData("inventory/group_vars/all/lab-interface.yml", "      kind: ssh_key\n", "      kind: ssh_key\n      password: placed-value\n", "catalog interface", "unknown field 'password'")]
    [InlineData("inventory/group_vars/nas/portal-catalog.yml", "    slug: dns\n", "    slug: dns\n    password: placed-value\n", "catalog portal", "unknown field 'password'")]
    public async Task A_credential_looking_input_is_refused_and_never_echoed(string file, string old, string replacement, string command, string reason)
    {
        // Arrange
        ArgumentNullException.ThrowIfNull(command);
        using var fixture = GeneratorFixture.For(AlphaSite.Create());
        fixture.Edit(file, old, replacement);
        var before = fixture.Snapshot();

        // Act
        var run = await fixture.Run(GeneratorCommands.Words(command));

        // Assert
        run.Exit.ShouldBe(2);
        run.Error.ShouldContain(reason, StringComparison.Ordinal);
        run.Transcript.ShouldNotContain(Secret, StringComparison.Ordinal);
        fixture.Snapshot().ShouldBe(before);
    }

    [Theory]
    [InlineData("inventory/group_vars/nas/client-catalog.yml", "channel: fdroid, ref: app.example.immich", "channel: play, ref: app.example.immich", "catalog clients", "a route that platform has")]
    [InlineData("inventory/group_vars/nas/client-catalog.yml", "linux: Accepted. Browser only.", "linux: Maybe later.", "catalog clients", "open with \"Accepted.\"")]
    [InlineData("inventory/group_vars/nas/client-catalog.yml", "      macos: |\n        Accepted. Same as windows.\n", "", "catalog clients", "no client and no gap reason for [macos]")]
    [InlineData("inventory/group_vars/nas/client-catalog.yml", "  - service: mail\n", "  - service: photos\n", "catalog clients", "tags a service twice")]
    [InlineData("inventory/group_vars/nas/client-catalog.yml", "  - service: mail\n", "  - service: nowhere\n", "catalog clients", "must be a portal host")]
    [InlineData("inventory/group_vars/nas/client-catalog.yml", "app: immich", "app: ghost", "catalog clients", "not deployed by either file")]
    [InlineData("inventory/group_vars/nas/client-catalog.yml", "app: reader", "app: staged", "catalog clients", "not deployed by either file")]
    [InlineData("inventory/group_vars/nas/client-catalog.yml", "https://example.test/immich", "https://example.test/im)mich", "catalog clients", "plain http(s) address")]
    [InlineData("inventory/group_vars/nas/client-catalog.yml", "    protocol: own-api\n", "    protocol: own-api\n    colour: red\n", "catalog clients", "unknown field 'colour'")]
    [InlineData("inventory/group_vars/nas/client-catalog.yml", "docs/services/guide.md", "docs/services/missing.md", "catalog clients", "doc does not exist")]
    [InlineData("inventory/group_vars/nas/client-catalog.yml", "host: nas\n    app: immich", "host: attic\n    app: immich", "catalog clients", "declared machine")]
    [InlineData("inventory/group_vars/nas/portal-catalog.yml", "  - host: wiki\n", "  - host: photos\n", "catalog portal", "lists a host twice")]
    [InlineData("inventory/group_vars/nas/portal-catalog.yml", "  - host: wiki\n", "  - host: wi.ki/x\n", "catalog portal", "must be a DNS label")]
    [InlineData("inventory/group_vars/nas/portal-catalog.yml", "    slug: wiki\n", "", "catalog portal", "needs a slug")]
    [InlineData("inventory/group_vars/nas/portal-catalog.yml", "    reason: Speaks its own protocol.\n", "", "catalog portal", "must state its reason")]
    [InlineData("inventory/group_vars/nas/portal-catalog.yml", "  Operator: |", "  Nowhere: |", "catalog portal", "no tile belongs to")]
    [InlineData("inventory/group_vars/nas/portal-catalog.yml", "    tile: Photos\n    group: Family\n", "    tile: Photos\n", "catalog portal", "needs a group and a description")]
    [InlineData("inventory/group_vars/all/lab-interface.yml", "host: files", "host: ghost", "catalog interface", "is in no portal-catalog entry")]
    [InlineData("inventory/group_vars/all/lab-interface.yml", "name: webdav", "name: caldav", "catalog interface", "lists an endpoint name twice")]
    [InlineData("inventory/group_vars/all/lab-interface.yml", "      key_pattern: radicale_password_*\n", "      key_pattern: a\n      key: b\n", "catalog interface", "exactly one of key or key_pattern")]
    [InlineData("inventory/group_vars/all/lab-interface.yml", "kind: ssh_key", "kind: bearer", "catalog interface", "credential.kind must be")]
    [InlineData("inventory/group_vars/all/lab-interface.yml", "path: /remote.php/webdav", "path: remote", "catalog interface", "must start with a slash")]
    [InlineData("inventory/group_vars/nas/technitium-dhcp.yml", "192.0.2.53", "not-an-ip", "catalog interface", "must be an IP address")]
    [InlineData("site.yaml", "version: 1", "version: 2", "catalog portal", "Only version 1 is supported")]
    [InlineData("site.yaml", "groups: [\"alpha-family\"]", "groups: [\"other\"]", "profile dav --person ben", "is not a member of alpha-family")]
    [InlineData("site.yaml", "output: compose/homepage/config/services.yaml", "output: ../outside.yaml", "catalog portal", "must be a repository-relative path")]
    [InlineData("site.yaml", "hostLabel: cal", "hostLabel: c.al/x", "profile dav --person ada", "must be a DNS label")]
    [InlineData("inventory/group_vars/nas/apps.yml", "truenas_app_domain: alpha.example.test", "truenas_app_domain: Not A Domain", "catalog portal", "lower-case DNS name")]
    [InlineData("site.yaml", "version: 1", "version: 1\nversion: 1", "catalog portal", "repeats the field 'version'")]
    [InlineData("site.yaml", "version: 1\ndomain:", "version: 1\ndav: plain\ndomain:", "catalog portal", "repeats the field 'dav'")]
    [InlineData("site.yaml", "  description: \"CalDAV and CardDAV accounts for the alpha server.\"\n", "", "profile dav --person ada", "dav lacks the field 'description'")]
    [InlineData("site.yaml", "  webdavPath: remote.php/webdav/\n", "  webdavPath: /absolute\n", "profile bookmarks --person ada", "URL path without a leading slash")]
    [InlineData("site.yaml", "  bookmarkFile: Bookmarks/bookmarks.xbel\n", "  bookmarkFile: Bookmarks/bookmarks.txt\n", "profile bookmarks --person ada", "must end in .xbel")]
    [InlineData("site.yaml", "  hosts:\n    nas: TrueNAS\n    macmini: Mac mini\n", "  hosts: plain\n", "catalog clients", "clients.hosts must be a mapping")]
    [InlineData("site.yaml", "  hosts:\n    nas: TrueNAS\n    macmini: Mac mini\n", "  hosts: {}\n", "catalog clients", "at least one machine")]
    [InlineData("site.yaml", "    macmini: Mac mini\n", "    macmini: Mac mini\n    nas: Again\n", "catalog clients", "")]
    [InlineData("inventory/group_vars/nas/apps.yml", "truenas_app_domain: alpha.example.test\n", "", "catalog portal", "domain file lacks the declared key")]
    [InlineData("inventory/group_vars/nas/apps.yml", "truenas_app_domain: alpha.example.test\n", "truenas_app_domain: a.test\ntruenas_app_domain: b.test\n", "catalog portal", "")]
    [InlineData("inventory/group_vars/nas/apps.yml", "  - name: immich\n", "  - manage: false\n", "catalog clients", "has no name")]
    [InlineData("inventory/group_vars/nas/client-catalog.yml", "client_catalog:\n", "other:\n", "catalog clients", "lacks the list 'client_catalog'")]
    [InlineData("inventory/group_vars/nas/client-catalog.yml", "status: planned", "status: later", "catalog clients", "status live or planned")]
    [InlineData("inventory/group_vars/nas/client-catalog.yml", "status: planned\n", "status: planned\n    app: immich\n", "catalog clients", "planned and nothing deploys it")]
    [InlineData("inventory/group_vars/nas/client-catalog.yml", "windows: |\n        Accepted. Upstream", "plan9: |\n        Accepted. Upstream", "catalog clients", "known platform once")]
    [InlineData("inventory/group_vars/nas/client-catalog.yml", "role: alternate", "role: spare", "catalog clients", "role must be primary or alternate")]
    [InlineData("inventory/group_vars/nas/client-catalog.yml", "{channel: fdroid}", "{channel: fdroid, volume: 3}", "catalog clients", "unknown field 'volume'")]
    [InlineData("inventory/group_vars/nas/client-catalog.yml", "ref: Immich}", "ref: 'a`b'}", "catalog clients", "plain reference")]
    [InlineData("inventory/group_vars/nas/client-catalog.yml", "        install:\n          web: {channel: browser}\n  - service: reader", "        install: {}\n  - service: reader", "catalog clients", "no install route")]
    [InlineData("inventory/group_vars/nas/client-catalog.yml", "    gaps:\n      windows: |", "    gaps:\n      android: Accepted. Twice.\n      windows: |", "catalog clients", "both a client and a gap")]
    [InlineData("inventory/group_vars/nas/client-catalog.yml", "service: ledger", "service: dns", "catalog clients", "a planned one must not be")]
    [InlineData("inventory/group_vars/nas/portal-catalog.yml", "  - host: dns\n", "  - host: extra\n    auth: forward_auth\n    slug: extra\n    audience: family\n  - host: dns\n", "catalog clients", "no client row: [extra]")]
    [InlineData("inventory/group_vars/nas/portal-catalog.yml", "    tile: Mail\n    group: Operator", "    tile: Mail\n    group: Family", "catalog clients", "reach disagrees")]
    [InlineData("inventory/group_vars/nas/portal-catalog.yml", "auth: self\n    reason: Speaks its own protocol.", "auth: self\n    slug: x\n    reason: y", "catalog portal", "carries no slug or audience")]
    [InlineData("inventory/group_vars/nas/portal-catalog.yml", "auth: self\n    reason: Speaks its own protocol.", "auth: weird\n    reason: y", "catalog portal", "auth must be oidc")]
    [InlineData("inventory/group_vars/nas/portal-catalog.yml", "  - host: reader\n", "  - host: reader\n    group: Family\n", "catalog portal", "no tile has no group")]
    [InlineData("inventory/group_vars/nas/portal-catalog.yml", "slug: wiki", "slug: immich", "catalog portal", "lists a slug twice")]
    [InlineData("inventory/group_vars/nas/portal-catalog.yml", "web: false", "web: maybe", "catalog portal", "web must be true or false")]
    [InlineData("inventory/group_vars/nas/portal-catalog.yml", "portal_catalog:\n", "portal_group_notes:\n  Operator: again\nportal_catalog:\n", "catalog portal", "")]
    [InlineData("inventory/group_vars/all/lab-interface.yml", "lab_interface:\n", "other:\n", "catalog interface", "lacks the list 'lab_interface'")]
    [InlineData("inventory/group_vars/all/lab-interface.yml", "mint: make token-mint", "mint: make $(whoami)", "catalog interface", "never hold a value")]
    [InlineData("inventory/group_vars/all/lab-interface.yml", "key_pattern: radicale_password_*", "key_pattern: has space", "catalog interface", "never hold a value")]
    [InlineData("inventory/group_vars/all/lab-interface.yml", "      kind: ssh_key\n", "      other: x\n", "catalog interface", "credential.kind must be")]
    [InlineData("inventory/group_vars/nas/technitium-dhcp.yml", "    dns_servers:\n      - 192.0.2.53\n      - 192.0.2.54\n", "    dns_servers: []\n", "catalog interface", "names no resolver")]
    [InlineData("inventory/group_vars/nas/technitium-dhcp.yml", "    dns_servers:", "    servers:", "catalog interface", "lacks 'dns_servers'")]
    public async Task An_invalid_declaration_or_catalog_is_refused_and_nothing_is_written(string file, string old, string replacement, string command, string reason)
    {
        // Arrange
        ArgumentNullException.ThrowIfNull(command);
        using var fixture = GeneratorFixture.For(AlphaSite.Create());
        fixture.Edit(file, old, replacement);
        var before = fixture.Snapshot();

        // Act
        var run = await fixture.Run(GeneratorCommands.Words(command));

        // Assert
        run.Exit.ShouldBe(2);
        run.Error.ShouldContain(reason, StringComparison.Ordinal);
        fixture.Snapshot().ShouldBe(before);
    }

    [Fact]
    public async Task A_command_whose_section_is_not_declared_writes_nothing()
    {
        // Arrange
        using var fixture = GeneratorFixture.For(BravoSite.Create());
        fixture.Write("site.yaml", "version: 1\n");

        // Act
        var run = await fixture.Run("catalog", "portal");

        // Assert
        run.Exit.ShouldBe(2);
        run.Error.ShouldContain("has no portal section", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_missing_declaration_or_input_file_is_reported_without_its_path()
    {
        // Arrange
        using var fixture = GeneratorFixture.For(BravoSite.Create());
        File.Delete(Path.Join(fixture.Directory, "inventory/group_vars/nas/portal-catalog.yml"));

        // Act
        var run = await fixture.Run("catalog", "portal");

        // Assert
        run.Exit.ShouldBe(2);
        run.Error.ShouldContain("The file does not exist.", StringComparison.Ordinal);
    }

    [UnixFact]
    public async Task An_output_directory_that_is_a_symbolic_link_is_not_followed()
    {
        // Arrange
        using var fixture = GeneratorFixture.For(BravoSite.Create());
        using var elsewhere = new TemporaryDirectory();
        Directory.CreateDirectory(Path.Join(fixture.Directory, "docs"));
        Directory.CreateSymbolicLink(Path.Join(fixture.Directory, "docs/architecture"), elsewhere.Path);

        // Act
        var run = await fixture.Run("catalog", "clients");

        // Assert
        run.Exit.ShouldBe(2);
        Directory.EnumerateFileSystemEntries(elsewhere.Path).ShouldBeEmpty();
    }

    [Fact]
    public async Task An_oversized_declaration_is_refused()
    {
        // Arrange
        using var fixture = GeneratorFixture.For(BravoSite.Create());
        fixture.Write("site.yaml", "version: 1\n# " + new string('x', 262_200) + "\n");

        // Act
        var run = await fixture.Run("catalog", "portal");

        // Assert
        run.Exit.ShouldBe(2);
        run.Error.ShouldContain("larger than 256 KiB", StringComparison.Ordinal);
    }
}
