namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Proves the edges of the declaration and the inputs: sections that are not declared, optional fields, deployments that are read back, and files that cannot be read.</summary>
public sealed class GeneratorEdgeTests
{
    [Theory]
    [InlineData("profile dav --person ada")]
    [InlineData("profile bookmarks --person ada")]
    [InlineData("catalog portal")]
    [InlineData("catalog clients")]
    [InlineData("catalog interface")]
    public async Task A_command_whose_section_is_missing_says_so_and_writes_nothing(string command)
    {
        // Arrange
        ArgumentNullException.ThrowIfNull(command);
        using var fixture = GeneratorFixture.For(AlphaSite.Create());
        fixture.Write("site.yaml", "version: 1\n");

        // Act
        var run = await fixture.Run(GeneratorCommands.Words(command));

        // Assert
        run.Exit.ShouldBe(2);
        run.Error.ShouldContain("has no ", StringComparison.Ordinal);
        fixture.Exists("tmp/ada.mobileconfig").ShouldBeFalse();
    }

    [Fact]
    public async Task A_profile_without_a_roster_or_a_domain_is_refused()
    {
        // Arrange
        using var fixture = GeneratorFixture.For(AlphaSite.Create());
        var declaration = fixture.Read("site.yaml");
        fixture.Write("site.yaml", string.Concat(declaration.AsSpan(0, declaration.IndexOf("people:", StringComparison.Ordinal)), declaration.AsSpan(declaration.IndexOf("dav:", StringComparison.Ordinal))));

        // Act
        var noRoster = await fixture.Run("profile", "dav", "--person", "ada");

        // Assert
        noRoster.Exit.ShouldBe(2);
        noRoster.Error.ShouldContain("has no people section", StringComparison.Ordinal);

        using var other = GeneratorFixture.For(AlphaSite.Create());
        other.Write("site.yaml", other.Read("site.yaml").Replace("domain:\n  file: inventory/group_vars/nas/apps.yml\n  key: truenas_app_domain\n", string.Empty, StringComparison.Ordinal));
        var noDomain = await other.Run("profile", "dav", "--person", "ada");
        noDomain.Exit.ShouldBe(2);
        noDomain.Error.ShouldContain("has no domain section", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_profile_can_be_written_to_another_declared_directory()
    {
        // Arrange
        using var fixture = GeneratorFixture.For(AlphaSite.Create());
        fixture.Edit("site.yaml", "dav:\n  outputDirectory: tmp\n", "dav:\n  outputDirectory: out/profiles\n");
        fixture.Edit("site.yaml", "bookmarks:\n  outputDirectory: tmp\n", "bookmarks:\n  outputDirectory: out/marks\n");

        // Act, Assert
        var davProfile = await fixture.Run("profile", "dav", "--person", "ada");
        davProfile.Exit.ShouldBe(0);
        var bookmarkProfile = await fixture.Run("profile", "bookmarks", "--person", "ada");
        bookmarkProfile.Exit.ShouldBe(0);

        fixture.Exists("out/profiles/ada.mobileconfig").ShouldBeTrue();
        fixture.Exists("out/marks/ada.floccus.export.json").ShouldBeTrue();
        fixture.Exists("tmp/ada.mobileconfig").ShouldBeFalse();
    }

    [Fact]
    public async Task The_matrix_needs_no_portal_catalog_and_names_the_roster_members_of_a_group_that_does_not_hold_a_person()
    {
        // Arrange
        using var fixture = GeneratorFixture.For(AlphaSite.Create());
        fixture.Edit("site.yaml", "  familyGroup: Family\n  portalCatalog: inventory/group_vars/nas/portal-catalog.yml\n", string.Empty);

        // Act, Assert
        var catalog = await fixture.Run("catalog", "clients");
        catalog.Exit.ShouldBe(0);

        var unknown = await fixture.Run("profile", "dav", "--person", "nobody");

        unknown.Exit.ShouldBe(2);
        unknown.Error.ShouldContain("the roster has: [ada, ben]", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Stacks_without_a_name_or_a_mapping_are_not_running_and_a_missing_stack_list_is_empty()
    {
        // Arrange
        using var fixture = GeneratorFixture.For(AlphaSite.Create());
        fixture.Write("inventory/group_vars/standby/main.yml", "standby_stacks:\n  - plain\n  - state: running\n  - name: opencloud\n");

        // Act, Assert
        var unnamedStacks = await fixture.Run("catalog", "clients");
        unnamedStacks.Exit.ShouldBe(0);
        fixture.Read("docs/architecture/client-matrix.md").ShouldContain("| Files (OpenCloud) | TrueNAS + standby |", StringComparison.Ordinal);

        fixture.Write("inventory/group_vars/standby/main.yml", "other: 1\n");
        var missingStacks = await fixture.Run("catalog", "clients");
        missingStacks.Exit.ShouldBe(0);
        fixture.Read("docs/architecture/client-matrix.md").ShouldContain("| Files (OpenCloud) | TrueNAS |", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("version: 1\ndav: plain\n", "dav must be a mapping")]
    [InlineData("version: 1\ndav: &anchor {group: g}\n", "dav must be a mapping")]
    [InlineData("version: 1\ndav:\n  group: g\n", "dav lacks the field 'namespace'")]
    [InlineData("- a\n- b\n", "The declaration must be a mapping")]
    [InlineData("version: 1\nportal: !tagged {catalog: a, header: b, output: c}\n", "portal must be a mapping")]
    [InlineData("version: 1\ninterface:\n  endpoints: a.yml\n  portalCatalog: b.yml\n  dhcpFile: c.yml\n  generatedBy: x\n  source: y\n", "interface lacks the field 'output'")]
    public async Task A_declaration_that_is_not_the_exact_shape_is_refused_by_field_name(string declaration, string reason)
    {
        // Arrange
        ArgumentNullException.ThrowIfNull(declaration);
        using var fixture = GeneratorFixture.For(AlphaSite.Create());
        fixture.Write("site.yaml", declaration);

        // Act
        var run = await fixture.Run("catalog", "portal");

        // Assert
        run.Exit.ShouldBe(2);
        run.Error.ShouldContain(reason, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_missing_declaration_is_reported_without_its_path()
    {
        // Arrange
        using var fixture = GeneratorFixture.For(AlphaSite.Create());
        File.Delete(Path.Join(fixture.Directory, "site.yaml"));

        // Act
        var run = await fixture.Run("catalog", "portal");

        // Assert
        run.Exit.ShouldBe(2);
        run.Error.ShouldBe("A file cannot be read or written.\n");
    }

    [Fact]
    public async Task A_catalog_that_is_not_utf8_text_is_refused()
    {
        // Arrange
        using var fixture = GeneratorFixture.For(AlphaSite.Create());
        await File.WriteAllBytesAsync(Path.Join(fixture.Directory, "inventory/group_vars/nas/portal-catalog.yml"), [0xFF, 0xFE, 0xFD], TestContext.Current.CancellationToken);

        // Act
        var run = await fixture.Run("catalog", "portal");

        // Assert
        run.Exit.ShouldBe(2);
        run.Error.ShouldContain("The file is not UTF-8 text.", StringComparison.Ordinal);
    }

    [Fact]
    public void A_property_list_refuses_a_value_it_cannot_hold()
    {
        // Act
        Action write = () => PlistWriter.Write(new(StringComparer.Ordinal) { ["k"] = 1.5 });

        // Assert
        write.ShouldThrow<NotSupportedException>();
    }

    [Fact]
    public void A_property_list_holds_nested_empty_containers()
    {
        // Act
        var text = System.Text.Encoding.UTF8.GetString(PlistWriter.Write(new(StringComparer.Ordinal) { ["b"] = new List<object>(), ["a"] = new SortedDictionary<string, object>(StringComparer.Ordinal), ["c"] = true }));

        // Assert
        text.ShouldContain("\t<key>a</key>\n\t<dict>\n\t</dict>\n\t<key>b</key>\n\t<array>\n\t</array>\n\t<key>c</key>\n\t<true/>\n", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("  webdavPath: remote.php/webdav/\n", "bookmarks lacks the field 'webdavPath'")]
    [InlineData("  bookmarkFile: Bookmarks/bookmarks.xbel\n", "bookmarks lacks the field 'bookmarkFile'")]
    [InlineData("  outputDirectory: tmp\n", "lacks the field 'outputDirectory'")]
    public async Task A_bookmark_target_is_declared_and_never_assumed(string removed, string message)
    {
        // Arrange
        var site = SyntheticSites.Named("alpha");
        using var fixture = GeneratorFixture.For(site);
        fixture.Edit("site.yaml", removed, string.Empty);

        // Act
        var result = await fixture.Run("profile", "bookmarks", "--person", site.Person);

        // Assert
        result.Exit.ShouldBe(2);
        result.Error.ShouldContain(message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_profile_directory_is_declared_for_the_dav_profile_too()
    {
        // Arrange
        var site = SyntheticSites.Named("alpha");
        using var fixture = GeneratorFixture.For(site);
        fixture.Edit("site.yaml", "dav:\n  outputDirectory: tmp\n", "dav:\n");

        // Act
        var result = await fixture.Run("profile", "dav", "--person", site.Person);

        // Assert
        result.Exit.ShouldBe(2);
        result.Error.ShouldContain("dav lacks the field 'outputDirectory'", StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_app_that_is_disabled_but_not_parked_on_the_standby_is_still_managed()
    {
        // Arrange
        using var fixture = GeneratorFixture.For(AlphaSite.Create());
        fixture.Edit("inventory/group_vars/nas/apps.yml", "  - name: fallback\n    manage: false\n", "  - name: fallback\n    manage: false\n  - name: kept\n    manage: no\n  - name: quoted\n    manage: \"false\"\n");
        fixture.Edit("inventory/group_vars/standby/main.yml", "  - name: fallback\n", "  - name: fallback\n  - name: kept\n  - name: quoted\n");
        fixture.Edit("inventory/group_vars/nas/client-catalog.yml", "app: opencloud", "app: kept");
        fixture.Edit("inventory/group_vars/nas/client-catalog.yml", "app: reader", "app: quoted");

        // Act, Assert
        var catalog = await fixture.Run("catalog", "clients");
        catalog.Exit.ShouldBe(0);

        var page = fixture.Read("docs/architecture/client-matrix.md");
        page.ShouldContain("| Files (OpenCloud) | TrueNAS + standby |", StringComparison.Ordinal);
        page.ShouldContain("| Reader | TrueNAS + standby |", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_referenced_file_that_is_not_a_mapping_is_refused()
    {
        // Arrange
        using var fixture = GeneratorFixture.For(AlphaSite.Create());
        fixture.Write("inventory/group_vars/nas/apps.yml", "- one\n- two\n");

        // Act
        var run = await fixture.Run("catalog", "portal");

        // Assert
        run.Exit.ShouldBe(2);
        run.Error.ShouldContain("must hold a mapping", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Empty_deployment_lists_deploy_nothing_so_every_declared_app_is_refused()
    {
        // Arrange
        using var fixture = GeneratorFixture.For(AlphaSite.Create());
        fixture.Write("inventory/group_vars/nas/apps.yml", "truenas_app_domain: alpha.example.test\ntruenas_apps:\ntruenas_app_placement:\n");
        fixture.Write("inventory/group_vars/standby/main.yml", "standby_stacks:\n");

        // Act
        var run = await fixture.Run("catalog", "clients");

        // Assert
        run.Exit.ShouldBe(2);
        run.Error.ShouldContain("not deployed by either file", StringComparison.Ordinal);
    }
}
