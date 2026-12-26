using System.Globalization;

namespace SharedKernel.Workstation;

/// <summary>The rules that ufw has while it is enabled.</summary>
/// <param name="rules">The rules, at least one, in the order in which missing ones are added. Each port is named once for each network.</param>
/// <exception cref="ArgumentNullException"><paramref name="rules"/> is <see langword="null"/>.</exception>
public sealed class UfwDeclaration(IReadOnlyList<UfwRule> rules)
{
    /// <summary>Gets the rules.</summary>
    public IReadOnlyList<UfwRule> Rules { get; } = rules ?? throw new ArgumentNullException(nameof(rules));

    /// <summary>Gets why the declaration is invalid, or <see langword="null"/>.</summary>
    internal string? Problem
    {
        get
        {
            // WHY: Enabling ufw without a rule could cut the connection that the account uses.
            if (Rules.Count == 0)
            {
                return "rules must name at least one rule.";
            }

            for (var index = 0; index < Rules.Count; index++)
            {
                var problem = Rules[index] is { } rule ? rule.Problem : "port is missing.";
                if (problem is not null)
                {
                    return string.Create(CultureInfo.InvariantCulture, $"rules[{index}].{problem}");
                }
            }

            var repeated = Rules.CountBy(static rule => rule.From is null ? rule.Port : $"{rule.Port} from {rule.From}").FirstOrDefault(static rule => rule.Value > 1).Key;
            return repeated is null ? null : $"rules names {repeated} more than once.";
        }
    }
}
