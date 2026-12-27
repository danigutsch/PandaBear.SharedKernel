using System.Text;
using System.Text.Json.Nodes;

namespace SharedKernel.Workstation;

/// <summary>
/// One TOML file of Codex with the declared settings: its user configuration, or the file of a profile. A declared table is replaced as a
/// whole. Codex before 0.134.0 also reads the profiles in <c>[profiles.*]</c> above the other settings, so a declared setting is removed there.
/// Every other line stays as it is, also <c>default_permissions</c> and <c>[permissions.*]</c>. What other files or the command line set above
/// this file is not seen.
/// </summary>
/// <param name="host">What the source can take from the host.</param>
internal sealed class CodexSettingsKind(SettingsHost host) : IHomeFileKind
{
    private const string Profiles = "profiles";
    private const char Mark = '\ufeff';

    /// <inheritdoc />
    public async Task<ReadOnlyMemory<byte>> Render(HomeFileContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        SettingsValues values = new(context, host);
        var declared = await values.Read(cancellationToken).ConfigureAwait(false);
        if (declared.Count == 0 || declared.ContainsKey(Profiles))
        {
            throw new InvalidOperationException($"The source must have at least one setting, and not {Profiles}, whose entries belong to the user.");
        }

        if (context.Installed is not { } installed)
        {
            values.RequireDecided(static _ => []);
            return TemplateText.Utf8.GetBytes(Merge(string.Empty, declared));
        }

        var text = TemplateText.Decode(installed.Span);
        var mark = text is [Mark, ..] ? 1 : 0;
        var merged = Merge(text[mark..], declared);
        values.RequireDecided(path => Lost(text[mark..], declared, path));
        return text.AsSpan(mark).SequenceEqual(merged) ? installed : TemplateText.Utf8.GetBytes(text[..mark] + merged);
    }

    private static string Merge(string installed, JsonObject declared)
    {
        var assignments = TomlText.Assignments(declared);
        var tables = TomlText.Tables(declared);
        var wanted = Identities(TomlScanner.Read(assignments + tables));
        var replaced = Declared(installed, declared);
        if (Identities(replaced).SequenceEqual(wanted))
        {
            return installed;
        }

        var ending = installed.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n";
        var kept = Without(installed, replaced).TrimEnd();
        kept += kept.Length == 0 ? string.Empty : ending;
        var separator = tables.Length == 0 || (assignments.Length == 0 && kept.Length == 0) ? string.Empty : ending;
        var merged = assignments.ReplaceLineEndings(ending) + kept + separator + tables.ReplaceLineEndings(ending);

        // WHY: An error of the scan must never reach the file, which decides what the agent may do.
        return Identities(Declared(merged, declared)).SequenceEqual(wanted)
            ? merged
            : throw new InvalidOperationException("The result does not hold exactly the declared settings, so the installed file was kept.");
    }

    /// <summary>Returns the statements of a text that set something that is declared, also in a profile.</summary>
    /// <exception cref="InvalidOperationException">A profile has a form whose settings are not single statements.</exception>
    private static TomlStatement[] Declared(string text, JsonObject declared)
    {
        var statements = TomlScanner.Read(text);
        var closed = statements.Find(static statement =>
            statement.Path[0] == Profiles && statement.Path.Length <= 2 && statement.Value != TomlStatement.Table);
        return closed is null
            ? [.. statements.Where(statement => declared.ContainsKey(statement.Path[0]) || (statement.Path is [Profiles, _, var name, ..] && declared.ContainsKey(name)))]
            : throw TomlScanner.Refused(text, closed.Start, $"has {Profiles} that are not tables, such as [{Profiles}.example]");
    }

    /// <summary>Returns the entries of a declared list that the installed text has, also in a profile, and the declared one does not. An entry that is no text is <see langword="null"/>.</summary>
    private static IEnumerable<string?> Lost(string installed, JsonObject declared, string[] path)
    {
        var kept = TomlScanner.Read(TomlText.Assignments(declared) + TomlText.Tables(declared)).SelectMany(statement => Entries(statement, path));
        return Declared(installed, declared).SelectMany(statement => Entries(statement, path)).Except(kept, StringComparer.Ordinal)
            .Select(static entry => entry is ['"' or '\'', ..] ? entry : null);
    }

    private static IEnumerable<string> Entries(TomlStatement statement, string[] path)
    {
        var place = statement.Path is [Profiles, _, .. var rest] ? rest : statement.Path;
        var isHeader = statement.Value is TomlStatement.Table or TomlStatement.TableEntry;
        if (place.AsSpan().StartsWith(path))
        {
            return isHeader || place.Length > path.Length ? [TomlStatement.Table] : TomlScanner.Entries(statement.Value);
        }

        // WHY: The members of a value above the list are not read one by one. Only one without the name of the list, also as an escape, cannot have it.
        return path.AsSpan().StartsWith(place) && !isHeader && statement.Value is ['{' or '[', ..]
            && (statement.Value.Contains(path[^1], StringComparison.Ordinal) || statement.Value.Contains('\\', StringComparison.Ordinal)) ? [statement.Value] : [];
    }

    private static string[] Identities(IEnumerable<TomlStatement> statements) => [.. statements.Select(static statement => statement.Identity).Order(StringComparer.Ordinal)];

    private static string Without(string text, TomlStatement[] removed)
    {
        StringBuilder kept = new();
        var position = 0;
        foreach (var statement in removed)
        {
            kept.Append(text, position, statement.Start - position);
            position = statement.End;
        }

        return kept.Append(text, position, text.Length - position).ToString();
    }
}
