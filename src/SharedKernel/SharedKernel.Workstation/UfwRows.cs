namespace SharedKernel.Workstation;

/// <summary>The rows that ufw prints, without comments and with single spaces.</summary>
/// <param name="output">The output of <c>ufw status</c> or <c>ufw show added</c>.</param>
/// <param name="guestBridge">The bridge of the declared guest, whose incoming rows decide nothing here, or <see langword="null"/>.</param>
internal sealed class UfwRows(string output, string? guestBridge = null)
{
    private readonly string[] _rows = [.. Lines(output)];

    /// <summary>Gets the first row, or an empty string.</summary>
    public string Header => _rows.FirstOrDefault(static row => row.Length > 0) ?? string.Empty;

    /// <summary>Returns the lines without comments and with single spaces.</summary>
    public static IEnumerable<string> Lines(string output) =>
        output.Split('\n').Select(static line => string.Join(' ', line.Split('#')[0].Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)));

    /// <summary>Reports whether the active rules hold a rule for one address family. A rule with a network is only for IPv4.</summary>
    /// <exception cref="InvalidOperationException">
    /// A row before it decides a part of the same traffic, or names the port in a way that is not understood, so adding the rule might not have
    /// the declared effect.
    /// </exception>
    public bool IsActive(UfwRule rule, bool ipv6)
    {
        foreach (var text in _rows)
        {
            var row = UfwRow.FromStatus(text);
            if (row is not null && (row.IsIpv6 != ipv6 || IsOfGuest(row)))
            {
                continue;
            }

            if (row is { IsIncoming: true, IsLimited: false }
                && row.Action == rule.Action
                && row.Source == (rule.From ?? UfwRow.Anywhere)
                && (row.Target == rule.Port || rule.Aliases.Contains(row.Target, StringComparer.Ordinal)))
            {
                return true;
            }

            if (row?.Decides(rule) ?? UfwRow.Mentions(text, rule))
            {
                throw Conflict(rule, text);
            }
        }

        return false;
    }

    /// <summary>Checks that the first stored rule for the same traffic, if there is one, is the declared one.</summary>
    /// <exception cref="InvalidOperationException">The stored rule is another one, or names the port in a way that is not understood.</exception>
    public void RequireNoStoredConflict(UfwRule rule)
    {
        foreach (var text in _rows)
        {
            var row = UfwRow.FromStored(text);
            if (row is not null && IsOfGuest(row))
            {
                continue;
            }

            if (row?.Decides(rule) ?? UfwRow.Mentions(text, rule))
            {
                if (row is null || !IsStored(row, rule))
                {
                    throw Conflict(rule, text);
                }

                return;
            }
        }
    }

    private static bool IsStored(UfwRow row, UfwRule rule) =>
        !row.IsLimited
        && row.Action == rule.Action
        && row.Source == (rule.From ?? UfwRow.Anywhere)
        && (row.Target == rule.Port || (rule.From is null && (row.Target == rule.PortWithoutProtocol || rule.Aliases.Contains(row.Target, StringComparer.Ordinal))));

    private bool IsOfGuest(UfwRow row) => guestBridge is not null && row.IsIncoming && row.Interface == guestBridge;

    private static InvalidOperationException Conflict(UfwRule rule, string row) =>
        new($"The existing ufw rule \"{row}\" conflicts with {rule.Description}. Review the rules and their order, and then run again.");
}
