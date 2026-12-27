using System.Globalization;

namespace SharedKernel.Workstation;

/// <summary>The rules that ufw has while it is enabled.</summary>
/// <param name="rules">The rules, at least one, in the order in which missing ones are added. Each port is named once for each network.</param>
/// <exception cref="ArgumentNullException"><paramref name="rules"/> is <see langword="null"/>.</exception>
public sealed class UfwDeclaration(IReadOnlyList<UfwRule> rules)
{
    /// <summary>Gets the rules.</summary>
    public IReadOnlyList<UfwRule> Rules { get; } = rules ?? throw new ArgumentNullException(nameof(rules));

    /// <summary>Returns why a rule does not go with a guest, or <see langword="null"/>. Its section alone decides what comes in on its bridge.</summary>
    /// <param name="address">The declared address of the bridge with its prefix, or <see langword="null"/>.</param>
    internal string? GuestProblem(string? address)
    {
        if (!Ipv4Range.TryParse(address, out var bridge))
        {
            return null;
        }

        for (var index = 0; index < Rules.Count; index++)
        {
            if (Ipv4Range.TryParse(Rules[index].From, out var from) && from.Prefix >= bridge.Prefix && from.Overlaps(bridge))
            {
                return string.Create(CultureInfo.InvariantCulture, $"rules[{index}].from is in the network of the bridge of guestVm, which only that section opens.");
            }
        }

        return null;
    }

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
