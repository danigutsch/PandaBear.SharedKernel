using System.Globalization;
using System.Text.RegularExpressions;
using SharedKernel.ConfigurationFiles.Yaml;

namespace SharedKernel.Inventory.Tool;

/// <summary>Renders the block of a registry reference from the registry's names and metadata. The registry never holds a value, so nothing a value could be is read.</summary>
internal static partial class SecretsDocRenderer
{
    /// <summary>Renders the lines between and including the two markers.</summary>
    /// <param name="section">The declared layout.</param>
    /// <param name="registry">The registry's root mapping.</param>
    /// <exception cref="FormatException">A declared list is missing, a required field is missing, or a value is not text.</exception>
    internal static IReadOnlyList<string> Render(SecretsDocSection section, YamlValue registry)
    {
        var lines = new List<string> { section.Begin };
        if (section.Preamble.Count > 0)
        {
            lines.Add(string.Empty);
            lines.AddRange(section.Preamble);
        }

        foreach (var table in section.Tables)
        {
            var entries = Entries(registry, table.List);
            lines.AddRange(["", Heading(table, entries), ""]);
            lines.Add("| " + string.Join(" | ", table.Columns.Select(static column => column.Header)) + " |");
            lines.Add("|" + string.Concat(table.Columns.Select(static _ => "---|")));
            lines.AddRange(entries.Select((entry, position) => Row(section, table, entry, position)));
        }

        lines.AddRange(["", section.End]);
        return lines;
    }

    private static IReadOnlyList<YamlValue> Entries(YamlValue registry, string list)
        => registry.Entries.FirstOrDefault(pair => pair.Key.Text == list).Value is { Kind: YamlValueKind.Sequence } sequence && sequence.Items.All(static item => item.Kind == YamlValueKind.Mapping)
            ? sequence.Items : throw new FormatException($"The registry has no list of entries named {list}.");

    private static string Heading(SecretsDocTable table, IReadOnlyList<YamlValue> entries)
    {
        var figures = new[] { entries.Count.ToString(CultureInfo.InvariantCulture) + (table.Counts.Count > 0 ? ":" : string.Empty) }
            .Concat(table.Counts.Select((count, position) => entries.Count(entry => count.When.Holds(entry)).ToString(CultureInfo.InvariantCulture) + " " + count.Label + (position < table.Counts.Count - 1 ? "," : string.Empty)));
        return $"{table.Heading} ({string.Join(' ', figures)})";
    }

    private static string Row(SecretsDocSection section, SecretsDocTable table, YamlValue entry, int position)
        => "| " + string.Join(" | ", table.Columns.Select(column => Cell(section, table, column, entry, position))) + " |";

    private static string Cell(SecretsDocSection section, SecretsDocTable table, SecretsDocColumn column, YamlValue entry, int position)
    {
        var where = string.Create(CultureInfo.InvariantCulture, $"{table.List}[{position}] column {column.Header}");
        string text;
        if (column.Field is null)
        {
            var words = column.Flags.Where(flag => flag.When.Holds(entry)).Select(flag => SecretsDocTemplate.Expand(flag.Text, entry)).ToArray();
            text = words.Length == 0 ? section.Empty : string.Join(", ", words);
        }
        else
        {
            var value = SecretsDocValue.Find(entry, column.Field);
            text = value is null && column.Required ? throw new FormatException($"{where}: the required field {column.Field} is missing.") : SecretsDocValue.Text(value, where);
        }

        return Fit(text, column);
    }

    private static string Fit(string text, SecretsDocColumn column)
    {
        var flat = Whitespace().Replace(text, " ").Trim().Replace("|", "\\|", StringComparison.Ordinal);
        flat = column.Limit > 0 && flat.Length > column.Limit ? flat[..(column.Limit - 1)].TrimEnd() + "…" : flat;
        return column.Code && flat.Length > 0 ? "`" + flat + "`" : flat;
    }

    [GeneratedRegex(@"\s+", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Whitespace();
}
