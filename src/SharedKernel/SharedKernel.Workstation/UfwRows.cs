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

    /// <summary>Checks that the first stored rule for the same port, if there is one, has the declared action.</summary>
    /// <exception cref="InvalidOperationException">The stored rule has another action.</exception>
    public void RequireNoStoredConflict(UfwRule rule)
    {
        string[] targets = [rule.Port, rule.PortWithoutProtocol, .. rule.Aliases];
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

    private static InvalidOperationException Conflict(UfwRule rule, string row) =>
        new($"The existing ufw rule \"{row}\" conflicts with {rule.Action} {rule.Port}. Review the rules and their order, and then run again.");
}
