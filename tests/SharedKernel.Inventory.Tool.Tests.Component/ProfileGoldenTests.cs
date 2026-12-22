namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Proves that each profile is exactly the golden file for two synthetic sites, and carries no credential.</summary>
public sealed class ProfileGoldenTests
{
    [Theory]
    [InlineData("alpha")]
    [InlineData("bravo")]
    public async Task The_calendar_profile_is_the_golden_property_list(string name)
    {
        // Arrange
        var site = SyntheticSites.Named(name);
        using var fixture = GeneratorFixture.For(site);

        // Act
        var run = await fixture.Run("profile", "dav", "--person", site.Person);

        // Assert
        run.ShouldNotLeakSecrets();
        run.Exit.ShouldBe(0, run.Transcript);
        GeneratorCommands.ShouldMatchGolden(fixture, site, $"tmp/{site.Person}.mobileconfig");
        fixture.Read($"tmp/{site.Person}.mobileconfig").ShouldNotContain("Password</key>", StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData("alpha")]
    [InlineData("bravo")]
    public async Task The_bookmark_profile_is_the_golden_JSON_with_explicit_empty_secrets(string name)
    {
        // Arrange
        var site = SyntheticSites.Named(name);
        using var fixture = GeneratorFixture.For(site);

        // Act
        var run = await fixture.Run("profile", "bookmarks", "--person", site.Person);

        // Assert
        run.ShouldNotLeakSecrets();
        run.Exit.ShouldBe(0, run.Transcript);
        GeneratorCommands.ShouldMatchGolden(fixture, site, $"tmp/{site.Person}.floccus.export.json");
        fixture.Read($"tmp/{site.Person}.floccus.export.json").ShouldContain("\"password\": \"\"", StringComparison.Ordinal);
        fixture.Read($"tmp/{site.Person}.floccus.export.json").ShouldContain("\"passphrase\": \"\"", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_name_with_an_apostrophe_is_written_as_the_golden_file_has_it()
    {
        // Arrange
        var site = SyntheticSites.Named("alpha");
        using var fixture = GeneratorFixture.For(site);

        // Act
        var run = await fixture.Run("profile", "dav", "--person", site.Second);

        // Assert
        run.ShouldNotLeakSecrets();
        run.Exit.ShouldBe(0, run.Transcript);
        GeneratorCommands.ShouldMatchGolden(fixture, site, $"tmp/{site.Second}.mobileconfig");
    }

    [Fact]
    public async Task A_second_render_is_byte_identical_and_leaves_no_temporary_file()
    {
        // Arrange
        var site = SyntheticSites.Named("alpha");
        using var fixture = GeneratorFixture.For(site);
        var davRun = await fixture.Run("profile", "dav", "--person", site.Person);
        davRun.ShouldNotLeakSecrets();
        var first = fixture.Snapshot();

        // Act
        var again = await fixture.Run("profile", "dav", "--person", site.Person);

        // Assert
        again.ShouldNotLeakSecrets();
        again.Exit.ShouldBe(0);
        again.Output.ShouldContain("unchanged", StringComparison.Ordinal);
        fixture.Snapshot().ShouldBe(first);
        Directory.EnumerateFiles(fixture.Directory, "*.tmp", SearchOption.AllDirectories).ShouldBeEmpty();
    }

    [Fact]
    public async Task The_profile_is_readable_by_its_owner_only()
    {
        // Arrange
        var site = SyntheticSites.Named("alpha");
        using var fixture = GeneratorFixture.For(site);

        // Act
        var bookmarksRun = await fixture.Run("profile", "bookmarks", "--person", site.Person);
        bookmarksRun.ShouldNotLeakSecrets();

        // Assert
        if (!OperatingSystem.IsWindows())
        {
            File.GetUnixFileMode(Path.Join(fixture.Directory, $"tmp/{site.Person}.floccus.export.json")).ShouldBe(UnixFileMode.UserRead | UnixFileMode.UserWrite);
        }
    }

    [Fact]
    public async Task Declared_wording_host_namespace_and_paths_reach_the_profile()
    {
        // Arrange
        var site = SyntheticSites.Named("alpha");
        using var fixture = GeneratorFixture.For(site);
        fixture.Edit("site.yaml", "namespace: test.alpha.dav", "namespace: test.other.dav");
        fixture.Edit("site.yaml", "hostLabel: cal", "hostLabel: dav");
        fixture.Edit("site.yaml", "webdavPath: remote.php/webdav/", "webdavPath: spaces/me");

        var davRun = await fixture.Run("profile", "dav", "--person", site.Person);
        davRun.ShouldNotLeakSecrets();
        var bookmarksRun = await fixture.Run("profile", "bookmarks", "--person", site.Person);
        bookmarksRun.ShouldNotLeakSecrets();

        // Act
        var plist = fixture.Read($"tmp/{site.Person}.mobileconfig");

        // Assert
        plist.ShouldContain("<string>test.other.dav.ada</string>", StringComparison.Ordinal);
        plist.ShouldContain("<string>dav.alpha.example.test</string>", StringComparison.Ordinal);
        fixture.Read($"tmp/{site.Person}.floccus.export.json").ShouldContain("https://files.alpha.example.test/spaces/me", StringComparison.Ordinal);
    }
}
