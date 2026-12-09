using SharedKernel.ConfigurationFiles.Yaml;

namespace SharedKernel.Inventory.Tool;

/// <summary>A declared test of one registry entry, such as a flag that is set or a field that opts out.</summary>
/// <param name="Kind">How the condition judges.</param>
/// <param name="Field">The dotted path of the field that a <see cref="SecretsDocConditionKind.Truthy"/> or <see cref="SecretsDocConditionKind.NotFalse"/> condition reads.</param>
/// <param name="Children">The conditions that a combining condition joins.</param>
internal sealed record SecretsDocCondition(SecretsDocConditionKind Kind, string Field, IReadOnlyList<SecretsDocCondition> Children)
{
    /// <summary>Judges one registry entry.</summary>
    /// <param name="entry">The entry.</param>
    internal bool Holds(YamlValue entry) => Kind switch
    {
        SecretsDocConditionKind.Truthy => SecretsDocValue.IsTruthy(SecretsDocValue.Find(entry, Field)),
        SecretsDocConditionKind.NotFalse => !SecretsDocValue.IsFalse(SecretsDocValue.Find(entry, Field)),
        SecretsDocConditionKind.All => Children.All(child => child.Holds(entry)),
        SecretsDocConditionKind.Any => Children.Any(child => child.Holds(entry)),
        _ => !Children[0].Holds(entry)
    };
}
