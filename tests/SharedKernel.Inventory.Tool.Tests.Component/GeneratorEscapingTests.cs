using System.Text.Json;
using System.Xml.Linq;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Proves that a declared value holding the special characters of an output format stays inside its field, and that an independent parser reads the result back.</summary>
public sealed class GeneratorEscapingTests
{
    private const string Nasty = "Zed <b>x</b> & \\\"q\\\" 'r' ]]> é中";

    [Fact]
    public async Task A_property_list_value_with_markup_is_escaped_and_reads_back_whole()
    {
        // Arrange
        var site = SyntheticSites.Named("alpha");
        using var fixture = GeneratorFixture.For(site);
        fixture.Edit("site.yaml", "displayName: \"Ben O'Neil\"", $"displayName: \"{Nasty}\"");

        // Act
        var run = await fixture.Run("profile", "dav", "--person", "ben");

        // Assert
        run.ShouldNotLeakSecrets();
        run.Exit.ShouldBe(0, run.Transcript);
        var text = fixture.Read("tmp/ben.mobileconfig");
        text.ShouldNotContain("<b>", StringComparison.Ordinal);
        text.ShouldContain("&lt;b&gt;x&lt;/b&gt; &amp; \"q\" 'r' ]]&gt; é中", StringComparison.Ordinal);
        var document = XDocument.Parse(text);
        var values = document.Descendants("string").Select(static element => element.Value).ToArray();
        values.ShouldContain("Alpha Lab calendars & contacts (Zed <b>x</b> & \"q\" 'r' ]]> é中)");
        document.DocumentType!.PublicId.ShouldBe("-//Apple//DTD PLIST 1.0//EN");
    }

    [Fact]
    public async Task A_JSON_value_with_quotes_and_a_backslash_is_escaped_and_reads_back_whole()
    {
        // Arrange
        using var fixture = GeneratorFixture.For(SyntheticSites.Named("alpha"));
        fixture.Edit("site.yaml", "label: \"Alpha bookmarks\"", "label: 'A \"quoted\" \\ back </script> é'");

        // Act
        var run = await fixture.Run("profile", "bookmarks", "--person", "ada");

        // Assert
        run.ShouldNotLeakSecrets();
        run.Exit.ShouldBe(0, run.Transcript);
        using var document = JsonDocument.Parse(fixture.Read("tmp/ada.floccus.export.json"));
        document.RootElement.EnumerateArray().ShouldHaveSingleItem().GetProperty("label").GetString().ShouldBe("A \"quoted\" \\ back </script> é (alpha.example.test)");
        fixture.Read("tmp/ada.floccus.export.json").ShouldContain("\\\"quoted\\\" \\\\ back", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_tile_or_description_that_looks_like_yaml_is_quoted_and_keeps_its_value()
    {
        // Arrange
        using var fixture = GeneratorFixture.For(SyntheticSites.Named("alpha"));
        fixture.Edit("inventory/group_vars/nas/portal-catalog.yml", "tile: Photos", "tile: \"a: b # c\"");
        fixture.Edit("inventory/group_vars/nas/portal-catalog.yml", "group: Family\n    description: Immich", "group: \"Yes\"\n    description: Immich");

        // Act
        var run = await fixture.Run("catalog", "portal");

        // Assert
        run.ShouldNotLeakSecrets();
        run.Exit.ShouldBe(0, run.Transcript);
        var page = fixture.Read("compose/homepage/config/services.yaml");
        page.ShouldContain("- 'Yes':\n    - 'a: b # c':\n", StringComparison.Ordinal);
        page.ShouldContain("description: 'It''s up: yes # really'", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_markdown_value_with_cell_and_markup_characters_cannot_end_its_cell_or_open_markup()
    {
        // Arrange
        using var fixture = GeneratorFixture.For(SyntheticSites.Named("alpha"));
        fixture.Edit("inventory/group_vars/nas/client-catalog.yml", "label: Photos (Immich)", "label: \"Pho|tos <i>(x)</i> [y]\"");
        fixture.Edit("inventory/group_vars/nas/client-catalog.yml", "- name: Immich\n", "- name: \"Imm|ich <script> `c`\"\n");

        // Act
        var run = await fixture.Run("catalog", "clients");

        // Assert
        run.ShouldNotLeakSecrets();
        run.Exit.ShouldBe(0, run.Transcript);
        var page = fixture.Read("docs/architecture/client-matrix.md");
        page.ShouldNotContain("<script>", StringComparison.Ordinal);
        page.ShouldNotContain("<i>", StringComparison.Ordinal);
        page.ShouldContain("| Pho\\|tos &lt;i&gt;(x)&lt;/i&gt; \\[y\\] |", StringComparison.Ordinal);
        foreach (var table in page.Split("\n\n").Where(static block => block.StartsWith('|', StringComparison.Ordinal)))
        {
            table.Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(GeneratorCommands.ColumnCount).Distinct().ShouldHaveSingleItem();
        }
    }

    [Fact]
    public async Task A_note_cannot_leave_its_comment()
    {
        // Arrange
        using var fixture = GeneratorFixture.For(SyntheticSites.Named("alpha"));
        fixture.Edit("inventory/group_vars/nas/portal-catalog.yml", "    note: Operator tile.\n", "    note: |\n      first\n      - evil: injected\n");

        // Act
        var run = await fixture.Run("catalog", "portal");

        // Assert
        run.ShouldNotLeakSecrets();
        run.Exit.ShouldBe(0, run.Transcript);
        fixture.Read("compose/homepage/config/services.yaml").ShouldContain("    # first\n    # - evil: injected\n    - Status:", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_control_character_in_a_value_is_refused()
    {
        // Arrange
        using var fixture = GeneratorFixture.For(SyntheticSites.Named("alpha"));
        fixture.Edit("site.yaml", "displayName: \"Ben O'Neil\"", "displayName: \"Ben\\u0007Bell\"");

        // Act
        var run = await fixture.Run("profile", "dav", "--person", "ben");

        // Assert
        run.ShouldNotLeakSecrets();
        run.Exit.ShouldBe(2);
        fixture.Exists("tmp/ben.mobileconfig").ShouldBeFalse();
    }
}
