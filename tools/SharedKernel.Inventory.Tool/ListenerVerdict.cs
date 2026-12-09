using System.Globalization;

namespace SharedKernel.Inventory.Tool;

/// <summary>Judges a census of listening sockets against what the declaration allows to listen.</summary>
internal static class ListenerVerdict
{
    /// <summary>
    /// Returns the findings, or none. <c>stale</c> matters as much as <c>undeclared</c>: an expectation that outlives its service is how an allow-list stops
    /// describing the host, and the next thing that binds that port is already forgiven. An IPv6 socket is judged against its own list, because a port
    /// declared for IPv4 says nothing about the family that no address translation stands in front of.
    /// </summary>
    /// <param name="actual">The census.</param>
    /// <param name="policy">What may listen.</param>
    /// <param name="classifier">Decides which sockets are reachable.</param>
    internal static IReadOnlyList<ListenerFinding> Judge(IReadOnlySet<ListenerSocket> actual, ListenerPolicy policy, ListenerClassifier classifier)
    {
        var findings = new List<ListenerFinding>();
        foreach (var socket in actual.OrderBy(static s => s.Port).ThenBy(static s => s.Address, StringComparer.Ordinal))
        {
            if (!classifier.ReachableFromSegment(socket))
            {
                continue;
            }

            var routable = ListenerClassifier.GloballyRoutable(socket);
            if (policy.Declared.Contains(socket) || Covered(policy.Switched, socket.Port) || Covered(routable ? policy.ExpectedV6 : policy.Expected, socket.Port))
            {
                continue;
            }

            findings.Add(routable
                ? new("undeclared_v6", socket.Label, "listening on a globally routable IPv6 address, which is not address-translated: the edge firewall is the only control in front of it and no check reads it, and no expectedV6 entry claims it")
                : new("undeclared", socket.Label, "listening where the segment can reach it, declared nowhere"));
        }

        var live = actual.Select(static s => s.Port).ToHashSet();
        var liveV6 = actual.Where(ListenerClassifier.GloballyRoutable).Select(static s => s.Port).ToHashSet();
        findings.AddRange(policy.Expected.Where(entry => !live.Any(entry.Covers)).Select(static entry => new ListenerFinding("stale", entry.Key,
            $"{entry.Key} is expected, but nothing is listening on it: drop the entry or find out why")));
        findings.AddRange(policy.ExpectedV6.Where(entry => !liveV6.Any(entry.Covers)).Select(static entry => new ListenerFinding("stale", entry.Key,
            $"{entry.Key} is expected on IPv6, but nothing is listening there: drop the entry or find out why. An allow-list that outlives its listener forgives whatever binds that number next, and on v6 that is internet-facing")));
        return findings;
    }

    /// <summary>Returns the ports that the census calls unreachable from the segment, and so pinned to loopback or the tailnet.</summary>
    internal static IReadOnlyList<int> Pinned(IReadOnlySet<ListenerSocket> actual, ListenerClassifier classifier)
    {
        var reachable = actual.Where(classifier.ReachableFromSegment).Select(static s => s.Port).ToHashSet();
        return actual.Select(static s => s.Port).Distinct().Where(port => !reachable.Contains(port)).Order().ToArray();
    }

    /// <summary>Formats a list of ports for a line of output.</summary>
    internal static string Join(IEnumerable<int> ports) => string.Join(", ", ports.Select(static port => port.ToString(CultureInfo.InvariantCulture)));

    private static bool Covered(IReadOnlyList<ListenerExpectation> entries, int port) => entries.Any(entry => entry.Covers(port));
}
