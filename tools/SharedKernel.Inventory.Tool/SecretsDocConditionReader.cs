using SharedKernel.ConfigurationFiles.Yaml;
using static SharedKernel.Inventory.Tool.SiteDeclarationFields;

namespace SharedKernel.Inventory.Tool;

/// <summary>Reads declared conditions: <c>truthy</c>, <c>notFalse</c>, <c>all</c>, <c>any</c>, <c>not</c> and <c>ref</c> to a named condition declared before.</summary>
internal static class SecretsDocConditionReader
{
    private static readonly string[] Keys = ["truthy", "notFalse", "all", "any", "not", "ref"];

    /// <summary>Reads a mapping of names to conditions, each of which may refer to an earlier one.</summary>
    /// <param name="node">The mapping, or <see langword="null"/> when none is declared.</param>
    /// <exception cref="FormatException">A condition is invalid or names one that is not declared before it.</exception>
    internal static Dictionary<string, SecretsDocCondition> Named(YamlValue? node)
    {
        var named = new Dictionary<string, SecretsDocCondition>(StringComparer.Ordinal);
        if (node is null)
        {
            return named;
        }

        if (node.Kind != YamlValueKind.Mapping || node.Tag is not null || node.Anchor is not null)
        {
            throw new FormatException("conditions must be a mapping.");
        }

        foreach (var (key, value) in node.Entries)
        {
            var name = SmokeDeclaration.Identifier(key, "A condition name");
            if (!named.TryAdd(name, Read(value, named)))
            {
                throw new FormatException("A condition name is declared once.");
            }
        }

        return named;
    }

    /// <summary>Reads one condition.</summary>
    /// <param name="node">The condition: a mapping of exactly one key.</param>
    /// <param name="named">The conditions a <c>ref</c> may name.</param>
    /// <exception cref="FormatException">The condition has none or several keys, an invalid field, or a reference that is not declared.</exception>
    internal static SecretsDocCondition Read(YamlValue node, IReadOnlyDictionary<string, SecretsDocCondition> named)
    {
        var fields = Fields(node, [], Keys);
        if (fields.Count != 1)
        {
            throw new FormatException("A condition has exactly one of truthy, notFalse, all, any, not and ref.");
        }

        var (kind, value) = (fields.Keys.Single(), fields.Values.Single());
        return kind switch
        {
            "truthy" => new(SecretsDocConditionKind.Truthy, SecretsDocTemplate.Path(Text(value)), []),
            "notFalse" => new(SecretsDocConditionKind.NotFalse, SecretsDocTemplate.Path(Text(value)), []),
            "all" => new(SecretsDocConditionKind.All, string.Empty, Many(value, named)),
            "any" => new(SecretsDocConditionKind.Any, string.Empty, Many(value, named)),
            "not" => new(SecretsDocConditionKind.Not, string.Empty, [Read(value, named)]),
            _ => named.TryGetValue(Text(value), out var target) ? target : throw new FormatException("A ref names a condition declared before it.")
        };
    }

    private static SecretsDocCondition[] Many(YamlValue node, IReadOnlyDictionary<string, SecretsDocCondition> named)
        => Items(node) is { Count: > 0 } items ? [.. items.Select(item => Read(item, named))] : throw new FormatException("all and any list at least one condition.");
}
