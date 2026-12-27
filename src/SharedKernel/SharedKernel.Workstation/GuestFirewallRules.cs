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

    /// <summary>
    /// Reports whether the guest reaches the proxy and nothing else, whatever other rules there are: both allowing rules come before the refusing
    /// one, and no other rule before it lets anything in on the bridge. Without the refusing rule for IPv6 there is no such rule for IPv6 at all.
    /// </summary>
    /// <param name="status">The output of <c>ufw status</c>.</param>
    public bool AreFirst(string status)
    {
        var rows = Rows(status);
        return HoldBeforeOthers([.. rows.Where(static row => !row.IsIpv6)], isNeeded: true) && HoldBeforeOthers([.. rows.Where(static row => row.IsIpv6)], isNeeded: false);
    }

    /// <summary>
    /// Returns the commands that put the rules first. ufw does not move a rule that it has, so such a rule is deleted right before it is added. The
    /// refusing rule goes first, so that the guest reaches less and not more while the other two follow.
    /// </summary>
    /// <param name="status">The output of <c>ufw status</c>.</param>
    public IEnumerable<string[]> Changes(string status)
    {
        var rows = Rows(status);
        foreach (var rule in _rules.Reverse())
        {
            string[] arguments = rule.Command.Split(' ');
            if (rows.Any(row => Is(row, rule)))
            {
                yield return ["delete", .. arguments];
            }

            yield return ["prepend", .. arguments];
        }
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

    private bool HoldBeforeOthers(UfwRow[] rows, bool isNeeded)
    {
        var refusal = Array.FindIndex(rows, row => Is(row, _rules[^1]));
        var earlier = refusal < 0 ? rows : rows[..refusal];
        return (!isNeeded || (refusal >= 0 && _rules[..^1].All(rule => earlier.Any(row => Is(row, rule)))))
            && earlier.All(row => !IsOpening(row) || _rules.Any(rule => Is(row, rule)));
    }

    // WHY: A name that ends with a plus sign stands for every interface that starts like it.
    private bool IsOpening(UfwRow row) => row.Action is "allow" or "limit"
        && (row.Interface is not { } name || name == bridge || (name is [.. var start, '+'] && bridge.StartsWith(start, StringComparison.Ordinal)));
}
