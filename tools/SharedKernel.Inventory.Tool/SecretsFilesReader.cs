using SharedKernel.ConfigurationFiles.Yaml;
using static SharedKernel.Inventory.Tool.EndpointDeclaration;
using static SharedKernel.Inventory.Tool.SiteDeclarationFields;

namespace SharedKernel.Inventory.Tool;

/// <summary>Reads the <c>files</c> section of a secrets declaration.</summary>
internal static class SecretsFilesReader
{
    private static readonly string[] InputTypes = ["yaml", "json", "dotenv", "ini", "binary"];

    /// <summary>Reads and validates the section.</summary>
    /// <param name="node">The section.</param>
    /// <exception cref="FormatException">The section is incomplete, ambiguous or holds an invalid value.</exception>
    internal static SecretsFilesSection Read(YamlValue node)
    {
        var fields = Fields(node, ["suffixes"], ["roots", "optionalRoots", "skip", "exclude", "inputType"]);
        var optional = List(fields, "optionalRoots", RootPath);
        var roots = fields.TryGetValue("roots", out var declared) ? Items(declared).Select(RootPath).ToArray() : optional.Count == 0 ? ["."] : [];
        var suffixes = Items(fields["suffixes"]).Select(Suffix).ToArray();
        var skip = List(fields, "skip", Name);
        var exclude = List(fields, "exclude", FileReference);
        var type = fields.TryGetValue("inputType", out var value) ? Text(value) : "yaml";
        if (suffixes.Length == 0 || !InputTypes.Contains(type, StringComparer.Ordinal) || HasRepeat(roots, optional, suffixes, skip, exclude))
        {
            throw new FormatException("files must declare at least one suffix, an inputType of yaml, json, dotenv, ini or binary, and no repeated entry.");
        }

        return new(roots, optional, suffixes, skip, exclude.ToHashSet(StringComparer.Ordinal), type);
    }

    private static bool HasRepeat(params IReadOnlyList<string>[] lists)
        => lists.Any(static list => list.Distinct(StringComparer.Ordinal).Count() != list.Count) || lists[0].Intersect(lists[1], StringComparer.Ordinal).Any();

    private static string RootPath(YamlValue value) => Text(value) == "." ? "." : FileReference(value);

    private static string Suffix(YamlValue value)
        => Text(value) is { Length: > 1 } text && text[0] == '.' && !text.Any(static c => c is '/' or '\\' or ':') ? text : throw new FormatException("A suffix must start with a dot and name no directory.");

    private static string Name(YamlValue value)
        => Text(value) is var text && !text.Any(static c => c is '/' or '\\' or ':') && text is not ("." or "..") ? text : throw new FormatException("A skipped directory is a single name.");
}
