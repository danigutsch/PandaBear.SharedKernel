using SharedKernel.ConfigurationFiles.Yaml;
using static SharedKernel.Inventory.Tool.SiteDeclarationFields;

namespace SharedKernel.Inventory.Tool;

/// <summary>Reads one table of the <c>document</c> section.</summary>
internal static class SecretsDocTableReader
{
    /// <summary>Reads and validates the table.</summary>
    /// <param name="node">The table.</param>
    /// <exception cref="FormatException">The table is incomplete, ambiguous or holds an invalid value.</exception>
    internal static SecretsDocTable Read(YamlValue node)
    {
        var fields = Fields(node, ["list", "heading", "columns"], ["counts", "conditions"]);
        var named = SecretsDocConditionReader.Named(fields.GetValueOrDefault("conditions"));
        var columns = Items(fields["columns"]).Select(column => Column(column, named)).ToArray();
        var counts = fields.TryGetValue("counts", out var declared) ? Items(declared).Select(count => Figure(count, named)).ToArray() : [];
        return columns.Length == 0 ? throw new FormatException("A table has at least one column.")
            : new(SecretsDocTemplate.Path(Text(fields["list"])), Text(fields["heading"]), counts, columns);
    }

    private static SecretsDocCount Figure(YamlValue node, Dictionary<string, SecretsDocCondition> named)
    {
        var fields = Fields(node, "label", "when");
        return new(Text(fields["label"]), SecretsDocConditionReader.Read(fields["when"], named));
    }

    private static SecretsDocColumn Column(YamlValue node, Dictionary<string, SecretsDocCondition> named)
    {
        var fields = Fields(node, ["header"], ["field", "flags", "code", "required", "limit"]);
        var flags = fields.TryGetValue("flags", out var declared) ? Items(declared).Select(flag => FlagWord(flag, named)).ToArray() : [];
        if (fields.ContainsKey("field") == fields.ContainsKey("flags") || (fields.ContainsKey("flags") && (flags.Length == 0 || fields.ContainsKey("code") || fields.ContainsKey("required"))))
        {
            throw new FormatException("A column fills from exactly one of a field, or a nonempty list of flags (which takes no code or required).");
        }

        return new(Text(fields["header"]).Replace("|", "\\|", StringComparison.Ordinal), fields.TryGetValue("field", out var field) ? SecretsDocTemplate.Path(Text(field)) : null,
            fields.TryGetValue("code", out var code) && Flag(code), fields.TryGetValue("required", out var required) && Flag(required),
            fields.TryGetValue("limit", out var limit) ? Count(limit, 10_000) : 0, flags);
    }

    private static SecretsDocFlag FlagWord(YamlValue node, Dictionary<string, SecretsDocCondition> named)
    {
        var fields = Fields(node, "text", "when");
        return new(SecretsDocTemplate.Validate(Text(fields["text"])), SecretsDocConditionReader.Read(fields["when"], named));
    }
}
