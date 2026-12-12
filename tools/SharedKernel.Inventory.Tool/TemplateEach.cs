using SharedKernel.ConfigurationFiles.Yaml;
using static SharedKernel.Custody.SiteDeclarationFields;

namespace SharedKernel.Inventory.Tool;

/// <summary>
/// Turns <c>each: { from, where, with, as }</c> into a list: one rendered <c>as</c> for every row of <c>from</c> that satisfies <c>where</c>. A <c>with</c>
/// entry looks up the one row of another source that a condition names and makes it a field of the row, so that a device can find its owner.
/// </summary>
internal static class TemplateEach
{
    private const int MaxDepth = 4;

    /// <summary>Tells whether a mapping is <c>each</c> and nothing else.</summary>
    internal static bool Is(YamlValue node)
        => node.Kind == YamlValueKind.Mapping && node.Tag is null && node.Entries.Count == 1 && node.Entries[0].Key is { Kind: YamlValueKind.Scalar, IsPlain: true, Text: "each" };

    /// <summary>Tells whether a mapping is <c>include</c> and nothing else: a value, such as a location, that a file or an encrypted key of the store holds.</summary>
    internal static bool IsInclude(YamlValue node)
        => node.Kind == YamlValueKind.Mapping && node.Tag is null && node.Entries.Count == 1 && node.Entries[0].Key is { Kind: YamlValueKind.Scalar, IsPlain: true, Text: "include" };

    /// <summary>Reads the value that <c>include</c> names.</summary>
    /// <exception cref="FormatException">The source is malformed.</exception>
    /// <exception cref="CustodyRefusalException">A source cannot be read.</exception>
    internal static object? Include(YamlValue node) => TemplateSource.Value(node.Entries[0].Value);

    /// <summary>Evaluates the mapping that <c>each</c> holds.</summary>
    /// <param name="node">The mapping with <c>from</c> and <c>as</c>.</param>
    /// <param name="outer">The scope of the enclosing row, or <see langword="null"/> at the top.</param>
    /// <exception cref="FormatException">The template is malformed, nests too deeply, or a lookup does not find exactly one row.</exception>
    /// <exception cref="CustodyRefusalException">A source cannot be read.</exception>
    internal static List<object?> Evaluate(YamlValue node, TemplateScope? outer)
    {
        if (Depth(outer) >= MaxDepth)
        {
            throw new FormatException("A template nests too deeply.");
        }

        var fields = Fields(node, ["from", "as"], ["where", "with"]);
        var result = new List<object?>();
        foreach (var row in TemplateSource.Rows(fields["from"]))
        {
            var current = new Dictionary<string, object?>(row, StringComparer.Ordinal);
            if (fields.TryGetValue("with", out var lookups))
            {
                Bind(lookups, current, outer);
            }

            var scope = new TemplateScope(current, outer);
            if (!fields.TryGetValue("where", out var condition) || TemplateWhere.Holds(condition, scope))
            {
                result.Add(TemplateValue.Render(fields["as"], scope));
            }
        }

        return result;
    }

    private static void Bind(YamlValue lookups, Dictionary<string, object?> current, TemplateScope? outer)
    {
        if (lookups.Kind != YamlValueKind.Mapping || lookups.Tag is not null)
        {
            throw new FormatException("with is a mapping of lookups.");
        }

        foreach (var (name, lookup) in lookups.Entries)
        {
            var fields = Fields(lookup, ["from"], ["where"]);
            var candidate = new TemplateScope(current, outer);
            var found = TemplateSource.Rows(fields["from"])
                .Where(row => !fields.TryGetValue("where", out var condition) || TemplateWhere.Holds(condition, new TemplateScope(row, candidate))).Take(2).ToArray();
            if (found.Length != 1 || !current.TryAdd(Text(name), found[0]))
            {
                throw new FormatException("A lookup finds exactly one row and a name that the row does not have already.");
            }
        }
    }

    private static int Depth(TemplateScope? scope)
    {
        var depth = 0;
        for (; scope is not null; scope = scope.Outer)
        {
            depth++;
        }

        return depth;
    }
}
