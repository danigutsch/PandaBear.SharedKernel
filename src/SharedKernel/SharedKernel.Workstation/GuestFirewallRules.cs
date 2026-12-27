using System.Globalization;

namespace SharedKernel.Workstation;

/// <summary>
/// The ufw rules of the bridge of a guest: two allow its address request and the proxy, and the third refuses everything else that comes in on the
/// bridge. Incus lets the guest reach a name server on the host whatever its network ACL says, so only the third rule stops that.
/// </summary>
/// <param name="bridge">The bridge.</param>
/// <param name="proxyPort">The port of the proxy.</param>
internal sealed class GuestFirewallRules(string bridge, int proxyPort)
{
    private readonly (string Command, string Traffic, string Action)[] _rules =
    [
        ($"allow in on {bridge} to any port 67 proto udp", $"67/udp on {bridge}", "allow"),
        (string.Create(CultureInfo.InvariantCulture, $"allow in on {bridge} to any port {proxyPort} proto tcp"), string.Create(CultureInfo.InvariantCulture, $"{proxyPort}/tcp on {bridge}"), "allow"),
        ($"deny in on {bridge}", $"{UfwRow.Anywhere} on {bridge}", "deny"),
    ];

    /// <summary>Gets the rules in the order that they must have, as the arguments of ufw.</summary>
    public IEnumerable<string> Commands => _rules.Select(static rule => rule.Command);

    /// <summary>Gets the rule that refuses what the other two do not allow.</summary>
    public string Refusal => _rules[^1].Command;

    /// <summary>
    /// Reports whether the guest reaches the proxy and nothing else, whatever other rules there are: both allowing rules come before the refusing
    /// one, and no other rule before it lets anything in on the bridge. For IPv6 the refusing rule is needed as soon as ufw has any rule for it.
    /// </summary>
    /// <param name="status">The output of <c>ufw status</c>.</param>
    public bool AreFirst(string status) => Changes(status).Count == 0;

    /// <summary>
    /// Returns the rules to put first, and whether ufw has each already. ufw does not move a rule that it has, so such a rule must be deleted before
    /// it is added. The refusing rule comes first and stays when it is right, so that the guest reaches less and not more meanwhile.
    /// </summary>
    /// <param name="status">The output of <c>ufw status</c>.</param>
    public IReadOnlyList<(string Command, bool IsPresent)> Changes(string status)
    {
        var rows = Rows(status);
        UfwRow[] ipv4 = [.. rows.Where(static row => !row.IsIpv6)];
        UfwRow[] ipv6 = [.. rows.Where(static row => row.IsIpv6)];
        var refusal = Array.FindIndex(ipv4, IsRefusal);
        var isBehind = IsBehindOpening(ipv4) || IsBehindOpening(ipv6);
        List<(string Command, bool IsPresent)> changes = [];
        if (isBehind || refusal < 0 || (ipv6.Length > 0 && !ipv6.Any(IsRefusal)))
        {
            changes.Add((Refusal, isBehind));
        }

        var first = isBehind || refusal < 0 ? 0 : refusal;
        foreach (var rule in _rules[..^1].Reverse())
        {
            var index = Array.FindIndex(ipv4, row => Is(row, rule));
            if (index < 0 || index >= first)
            {
                changes.Add((rule.Command, index >= 0));
            }
        }

        return changes;
    }

    /// <summary>Returns the first row before a refusing rule that is not understood and could let the guest in, or <see langword="null"/>.</summary>
    /// <param name="status">The output of <c>ufw status</c>.</param>
    public string? Unknown(string status)
    {
        string[] lines = [.. UfwRows.Lines(status).Where(static line => line is not ("" or "To Action From" or ['-', '-', ..]) && !line.StartsWith("Status: ", StringComparison.Ordinal))];
        var last = Array.FindLastIndex(lines, line => UfwRow.FromStatus(line) is { IsIncoming: true } row && IsRefusal(row));
        return lines.Take(Math.Max(last, 0)).FirstOrDefault(static line => UfwRow.FromStatus(line) is null);
    }

    /// <summary>
    /// Returns a rule for the traffic of one of the rules that does something else with it, or <see langword="null"/>. ufw keeps such a rule and
    /// adds no second one, without an error.
    /// </summary>
    /// <param name="status">The output of <c>ufw status</c>.</param>
    public string? Conflict(string status) =>
        Rows(status).FirstOrDefault(row => _rules.Any(rule => IsFor(row, rule.Traffic) && (row.Action != rule.Action || row.Text.Contains("(log", StringComparison.Ordinal))))?.Text;

    private static UfwRow[] Rows(string status) => [.. UfwRows.Lines(status).Select(UfwRow.FromStatus).OfType<UfwRow>().Where(static row => row.IsIncoming)];

    private static bool Is(UfwRow row, (string Command, string Traffic, string Action) rule) => row.Action == rule.Action && IsFor(row, rule.Traffic);

    private static bool IsFor(UfwRow row, string traffic) =>
        string.Join(' ', row.Text.Split(' ').Where(static word => word is not ['(', ..])) == $"{traffic} {row.Action.ToUpperInvariant()} {UfwRow.Anywhere}";

    private bool IsRefusal(UfwRow row) => Is(row, _rules[^1]);

    private bool IsBehindOpening(UfwRow[] rows) =>
        rows[..Math.Max(Array.FindIndex(rows, IsRefusal), 0)].Any(row => IsOpening(row) && !_rules.Any(rule => Is(row, rule)));

    // WHY: A name that ends with a plus sign stands for every interface that starts like it.
    private bool IsOpening(UfwRow row) => row.Action is "allow" or "limit"
        && (row.Interface is not { } name || name == bridge || (name is [.. var start, '+'] && bridge.StartsWith(start, StringComparison.Ordinal)));
}
