using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace SharedKernel.Workstation;

/// <summary>Writes the declared settings as TOML: texts, numbers, truth values, lists of them, and tables of all these.</summary>
internal static class TomlText
{
    /// <summary>Returns the assignments of the members that are no tables.</summary>
    /// <exception cref="InvalidOperationException">A name or a value has no plain form in TOML.</exception>
    public static string Assignments(JsonObject members) => string.Concat(
        members.Where(static member => member.Value is not JsonObject).Select(static member => $"{Name(member.Key)} = {Value(member.Value)}\n"));

    /// <summary>Returns the members that are tables, with an empty line between them.</summary>
    /// <exception cref="InvalidOperationException">A name or a value has no plain form in TOML, or a table is in a table.</exception>
    public static string Tables(JsonObject members) => string.Join('\n', members
        .Where(static member => member.Value is JsonObject)
        .Select(static member => $"[{Name(member.Key)}]\n{string.Concat(((JsonObject)member.Value!).Select(static entry => $"{Name(entry.Key)} = {Value(entry.Value)}\n"))}"));

    private static string Name(string name) => DeclarationRules.IsName(name, "-_") ? name : throw Unsupported();

    private static string Value(JsonNode? value) => value switch
    {
        JsonArray entries => $"[{string.Join(", ", entries.Select(Value))}]",
        JsonValue text when text.GetValueKind() == JsonValueKind.String => Quoted(text.GetValue<string>()),
        JsonValue plain => plain.ToJsonString(),
        _ => throw Unsupported(),
    };

    private static string Quoted(string text)
    {
        StringBuilder quoted = new("\"");
        foreach (var character in text)
        {
            quoted = character switch
            {
                '"' or '\\' => quoted.Append('\\').Append(character),

                // WHY: The line endings of the text are changed to those of the installed file, and these two characters count as some.
                _ when character is '\u2028' or '\u2029' || char.IsControl(character) =>
                    quoted.Append(CultureInfo.InvariantCulture, $"\\u{(int)character:X4}"),
                _ => quoted.Append(character),
            };
        }

        return quoted.Append('"').ToString();
    }

    private static InvalidOperationException Unsupported() => new(
        "The source can only have texts, numbers, truth values, and lists of them, also in one level of objects, with names made of letters, digits, - and _.");
}
