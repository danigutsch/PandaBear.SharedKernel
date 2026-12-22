namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Proves that check mode fails exactly when the committed file differs from a fresh render, and never writes.</summary>
public sealed class GeneratorCheckTests
{
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public async Task A_fresh_page_passes_and_a_one_character_edit_fails_without_being_rewritten(int index)
    {
        // Arrange
        var (command, output) = GeneratorCommands.Catalogs[index];

        // Act
        using var fixture = GeneratorFixture.For(SyntheticSites.Named("alpha"));

        // Assert
        var outcome = await fixture.Run(command);
        outcome.ShouldNotLeakSecrets();
        outcome.Exit.ShouldBe(0);
        var fresh = await fixture.Run([.. command, "--check"]);
        fresh.ShouldNotLeakSecrets();
        fresh.Exit.ShouldBe(0, fresh.Transcript);
        fresh.Output.ShouldBe($"OK {output} matches the declarations\n");

        var text = fixture.Read(output);
        fixture.Write(output, string.Concat(text.AsSpan(0, text.Length / 2), "~", text.AsSpan((text.Length / 2) + 1)));
        var before = fixture.Snapshot();
        var stale = await fixture.Run([.. command, "--check"]);
        stale.ShouldNotLeakSecrets();

        stale.Exit.ShouldBe(1);
        stale.Error.ShouldContain($"{output} is stale", StringComparison.Ordinal);
        fixture.Snapshot().ShouldBe(before);
    }

    [Fact]
    public async Task A_missing_page_fails_the_check_and_is_not_created()
    {
        // Arrange
        using var fixture = GeneratorFixture.For(SyntheticSites.Named("bravo"));

        // Act
        var run = await fixture.Run("catalog", "portal", "--check");

        // Assert
        run.ShouldNotLeakSecrets();
        run.Exit.ShouldBe(1);
        run.Error.ShouldContain("is missing", StringComparison.Ordinal);
        fixture.Exists("compose/homepage/config/services.yaml").ShouldBeFalse();
    }

    [Fact]
    public async Task A_profile_check_fails_after_an_edit_and_the_render_repairs_it()
    {
        // Arrange
        var site = SyntheticSites.Named("alpha");
        using var fixture = GeneratorFixture.For(site);
        var bookmarksRun = await fixture.Run("profile", "bookmarks", "--person", site.Person);
        bookmarksRun.ShouldNotLeakSecrets();
        var path = $"tmp/{site.Person}.floccus.export.json";

        // Act, Assert
        var check = await fixture.Run("profile", "bookmarks", "--person", site.Person, "--check");
        check.ShouldNotLeakSecrets();
        check.Exit.ShouldBe(0);

        fixture.Edit(path, "\"xbel\"", "\"html\"");
        var stale = await fixture.Run("profile", "bookmarks", "--person", site.Person, "--check");
        stale.ShouldNotLeakSecrets();
        stale.Exit.ShouldBe(1);
        fixture.Read(path).ShouldContain("\"html\"", StringComparison.Ordinal);

        var written = await fixture.Run("profile", "bookmarks", "--person", site.Person);
        written.ShouldNotLeakSecrets();
        written.Exit.ShouldBe(0);
        GeneratorCommands.ShouldMatchGolden(fixture, site, path);
    }

    [Fact]
    public async Task A_render_that_fails_leaves_the_committed_page_untouched()
    {
        // Arrange
        using var fixture = GeneratorFixture.For(SyntheticSites.Named("alpha"));
        var portalRun = await fixture.Run("catalog", "portal");
        portalRun.ShouldNotLeakSecrets();
        var before = fixture.Snapshot();
        fixture.Edit("inventory/group_vars/nas/portal-catalog.yml", "    slug: wiki\n", string.Empty);

        // Act
        var run = await fixture.Run("catalog", "portal");

        // Assert
        run.ShouldNotLeakSecrets();
        run.Exit.ShouldBe(2);
        fixture.Snapshot().Where(pair => pair.Key.StartsWith("compose", StringComparison.Ordinal)).ShouldBe(before.Where(pair => pair.Key.StartsWith("compose", StringComparison.Ordinal)));
    }
}
