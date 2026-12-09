namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>The generator commands of the golden tests and the file each one writes.</summary>
internal static class GeneratorCommands
{
    /// <summary>The catalog commands and their output files.</summary>
    internal static readonly (string[] Command, string Output)[] Catalogs =
    [
        (["catalog", "portal"], "compose/homepage/config/services.yaml"),
        (["catalog", "clients"], "docs/architecture/client-matrix.md"),
        (["catalog", "interface"], "docs/architecture/lab-interface.json")
    ];

    /// <summary>Compares a written file byte for byte with its expected text, with line feeds only.</summary>
    /// <param name="fixture">The fixture that holds the file.</param>
    /// <param name="site">The site with the expected text.</param>
    /// <param name="path">The repository-relative path.</param>
    internal static void ShouldMatchGolden(GeneratorFixture fixture, SyntheticSite site, string path)
    {
        var bytes = fixture.Bytes(path);
        bytes.Contains((byte)13).ShouldBeFalse();
        System.Text.Encoding.UTF8.GetString(bytes).ShouldBe(site.Expected[path].ReplaceLineEndings("\n"));
    }

    /// <summary>Splits a command line of plain words.</summary>
    /// <param name="command">The words, separated by one space.</param>
    internal static string[] Words(string command) => command.Split(' ');

    /// <summary>Counts the cells of a markdown table row, not counting an escaped bar as a separator.</summary>
    /// <param name="row">The row.</param>
    internal static int ColumnCount(string row)
        => System.Text.RegularExpressions.Regex.Split(row, @"(?<!\\)\|", System.Text.RegularExpressions.RegexOptions.None, TimeSpan.FromSeconds(1)).Length;
}
