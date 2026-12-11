using SharedKernel.ConfigurationFiles.Yaml;

namespace SharedKernel.Inventory.Tool;

/// <summary>
/// Chooses rows. A mapping holds when every entry does; a sequence of mappings holds when one of them does. An entry names a field of the row, or a
/// <c>{placeholder}</c> of the scope, and either a value it must equal (a list field holds it when one item equals it) or one of <c>in</c>, <c>contains</c> and <c>not</c>.
/// </summary>
internal static class TemplateWhere
{
    /// <summary>Tells whether the row that is the scope's own row satisfies the condition.</summary>
    /// <exception cref="FormatException">The condition is malformed.</exception>
    internal static bool Holds(YamlValue condition, TemplateScope scope)
    {
        if (condition.Tag is not null || condition.Anchor is not null)
        {
            throw new FormatException("A condition cannot be tagged or anchored.");
        }

        return condition.Kind switch
        {
            YamlValueKind.Sequence => condition.Items.Any(item => Holds(item, scope)),
            YamlValueKind.Mapping => condition.Entries.All(entry => Entry(entry.Key, entry.Value, scope)),
            _ => throw new FormatException("A condition is a mapping or a sequence of mappings."),
        };
    }

    private static bool Entry(YamlValue key, YamlValue matcher, TemplateScope scope)
    {
        if (key.Kind != YamlValueKind.Scalar || key.Text.Length == 0)
        {
            throw new FormatException("A condition names a field.");
        }

        var subject = key.Text[0] == '{' && key.Text[^1] == '}' ? scope.Lookup(key.Text[1..^1]) : Walk(scope.Row, key.Text.Split('.'));
        if (matcher.Kind != YamlValueKind.Mapping || matcher.Tag is not null)
        {
            return TemplateData.Equal(subject, TemplateValue.Render(matcher, scope));
        }

        if (matcher.Entries.Count != 1 || matcher.Entries[0].Key.Text is not ("in" or "contains" or "not" or "present"))
        {
            throw new FormatException("A matcher is in, contains, not or present.");
        }

        return Matches(matcher.Entries[0].Key.Text, subject, TemplateValue.Render(matcher.Entries[0].Value, scope));
    }

    private static bool Matches(string matcher, object? subject, object? expected) => matcher switch
    {
        "in" => expected is List<object?> choices ? choices.Any(choice => TemplateData.Equal(subject, choice)) : throw new FormatException("in needs a list."),
        "present" => expected is bool wanted ? Present(subject) == wanted : throw new FormatException("present needs true or false."),
        "contains" => TemplateData.Equal(subject is List<object?> ? subject : ListOf(subject), expected),
        _ => !TemplateData.Equal(subject, expected),
    };

    /// <summary>Follows a dotted field name through nested rows; a part that is missing yields <see langword="null"/>, so that a roster may omit optional sections.</summary>
    private static object? Walk(IReadOnlyDictionary<string, object?> row, string[] names)
    {
        object? current = row;
        foreach (var name in names)
        {
            if (current is not IReadOnlyDictionary<string, object?> next || !next.TryGetValue(name, out current))
            {
                return null;
            }
        }

        return current;
    }

    private static bool Present(object? subject) => subject switch
    {
        null => false,
        string text => text.Length > 0,
        bool flag => flag,
        List<object?> list => list.Count > 0,
        _ => true,
    };

    private static List<object?> ListOf(object? subject) => subject is null ? [] : [subject];
}
