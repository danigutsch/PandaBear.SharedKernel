namespace SharedKernel.Workstation;

/// <summary>The rows that ufw prints, without comments and with single spaces.</summary>
/// <param name="output">The output of <c>ufw status</c> or <c>ufw show added</c>.</param>
internal sealed class UfwRows(string output)
{
    private static readonly string[] Actions = ["ALLOW", "LIMIT", "DENY", "REJECT"];

    private readonly string[] _rows =
        [.. output.Split('\n').Select(static line => string.Join(' ', line.Split('#')[0].Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)))];

    /// <summary>Gets the first row, or an empty string.</summary>
    public string Header => _rows.FirstOrDefault(static row => row.Length > 0) ?? string.Empty;

    /// <summary>Reports whether the active rules hold a rule for one address family.</summary>
    /// <exception cref="InvalidOperationException">
    /// A row before it decides the same traffic in another way or for more traffic, so adding the rule would not have the declared effect.
    /// </exception>
    public bool IsActive(UfwRule rule, bool ipv6)
    {
        var suffix = ipv6 ? " (v6)" : string.Empty;
        var action = rule.Action.ToUpperInvariant();
        string[] same = [rule.Port, .. rule.Aliases];
        string[] overlapping = [.. same, rule.PortWithoutProtocol, "Anywhere", "Anywhere/" + rule.Protocol];
        foreach (var row in _rows)
        {
            if (same.Any(target => row == Row(target, action)))
            {
                return true;
            }

            if (overlapping.Any(target => Actions.Any(other => row == Row(target, other))))
            {
                throw Conflict(rule, row);
            }
        }

        return false;

        string Row(string target, string verb) => $"{target}{suffix} {verb} Anywhere{suffix}";
    }

    /// <summary>Reports whether the active rules hold a rule for traffic from its network.</summary>
    /// <exception cref="InvalidOperationException">
    /// A row before it decides a part of the same traffic, from anywhere or from an overlapping network, so adding the rule would not have the
    /// declared effect.
    /// </exception>
    public bool IsActiveFromNetwork(UfwRule rule)
    {
        var action = rule.Action.ToUpperInvariant();
        string[] same = [rule.Port, .. rule.Aliases];
        string[] overlapping = [.. same, rule.PortWithoutProtocol, "Anywhere", "Anywhere/" + rule.Protocol];
        foreach (var row in _rows)
        {
            if (row.Split(' ') is not [var target, var verb, var source] || !Actions.Contains(verb, StringComparer.Ordinal))
            {
                continue;
            }

            if (same.Contains(target, StringComparer.Ordinal) && (verb, source) == (action, rule.From))
            {
                return true;
            }

            if (overlapping.Contains(target, StringComparer.Ordinal) && (source == "Anywhere" || rule.Overlaps(source)))
            {
                throw Conflict(rule, row);
            }
        }

        return false;
    }

    /// <summary>Checks that the first stored rule for the same traffic, if there is one, has the declared action.</summary>
    /// <exception cref="InvalidOperationException">The stored rule has another action.</exception>
    public void RequireNoStoredConflict(UfwRule rule)
    {
        string[] targets = [rule.Port, rule.PortWithoutProtocol, .. rule.Aliases];
        if (rule.From is not null)
        {
            var stored = _rows.Select(static row => (Row: row, Words: row.Split(' '))).FirstOrDefault(entry => IsForNetwork(entry.Words, rule, targets));
            if (stored.Row is not null && stored.Row != "ufw " + string.Join(' ', rule.Command))
            {
                throw Conflict(rule, stored.Row);
            }

            return;
        }

        foreach (var row in _rows)
        {
            if (row.Split(' ') is ["ufw", ("allow" or "limit" or "deny" or "reject") and var verb, var target] && targets.Contains(target, StringComparer.Ordinal))
            {
                if (verb != rule.Action)
                {
                    throw Conflict(rule, row);
                }

                return;
            }
        }
    }

    /// <summary>Reports whether a stored rule decides a part of the traffic of a rule with a network.</summary>
    private static bool IsForNetwork(string[] words, UfwRule rule, string[] targets) => words switch
    {
        ["ufw", _, var target] => targets.Contains(target, StringComparer.Ordinal),
        ["ufw", _, "from", var source, "to", "any", "port", var port, .. var rest] =>
            port == rule.PortWithoutProtocol && rule.Overlaps(source) && (rest.Length == 0 || rest.SequenceEqual(["proto", rule.Protocol])),
        _ => false,
    };

    private static InvalidOperationException Conflict(UfwRule rule, string row) =>
        new($"The existing ufw rule \"{row}\" conflicts with {rule.Description}. Review the rules and their order, and then run again.");
}
