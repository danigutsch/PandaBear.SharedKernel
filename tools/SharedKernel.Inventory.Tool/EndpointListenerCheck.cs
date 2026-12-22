namespace SharedKernel.Inventory.Tool;

/// <summary>
/// Proves which ports of one host answer from where the tool runs, and judges the host's declared census. Ports that must be open must accept a
/// connection; ports that must be closed must not, and a refusal is told apart from a missing answer. Every probe is one connection that sends nothing.
/// </summary>
internal sealed class EndpointListenerCheck(EndpointListenerSection section, TimeSpan deadline, SmokeReport report)
{
    /// <summary>Runs the declared port checks, then the census when one was read.</summary>
    /// <param name="census">The parsed census, or <see langword="null"/> when none is declared.</param>
    /// <param name="ct">Cancels the probes.</param>
    public async Task Run(IReadOnlySet<ListenerSocket>? census, CancellationToken ct)
    {
        foreach (var port in section.Open)
        {
            var state = await ListenerProbe.Connect(section.Address, port, deadline, ct).ConfigureAwait(false);
            await report.Add(state == ListenerState.Open
                ? SmokeVerdict.Pass($"{ListenerProbe.Label(section.Address, port)} accepts connections")
                : SmokeVerdict.Fail($"{ListenerProbe.Label(section.Address, port)} must be open: {ListenerProbe.Describe(state)}")).ConfigureAwait(false);
        }

        foreach (var port in section.Closed)
        {
            var state = await ListenerProbe.Connect(section.Address, port, deadline, ct).ConfigureAwait(false);
            await report.Add(Closed(port, state)).ConfigureAwait(false);
        }

        if (census is not null && section.Census is { } declared)
        {
            await Census(census, declared, ct).ConfigureAwait(false);
        }
    }

    private SmokeVerdict Closed(int port, ListenerState state) => state switch
    {
        ListenerState.Refused => SmokeVerdict.Pass($"{ListenerProbe.Label(section.Address, port)} refuses connections, as declared"),
        ListenerState.Timeout => SmokeVerdict.Pass($"{ListenerProbe.Label(section.Address, port)} does not answer (filtered or dropped); nothing accepts a connection, but the port is not proven closed"),
        ListenerState.Open => SmokeVerdict.Fail($"{ListenerProbe.Label(section.Address, port)} must be closed, but it accepts connections"),
        _ => SmokeVerdict.Fail($"{ListenerProbe.Label(section.Address, port)} must be closed: {ListenerProbe.Describe(state)}")
    };

    private async Task Census(IReadOnlySet<ListenerSocket> actual, EndpointCensus declared, CancellationToken ct)
    {
        var classifier = new ListenerClassifier(declared.Tailnet);
        var findings = ListenerVerdict.Judge(actual, declared.Policy, classifier).ToList();
        var reachable = actual.Where(classifier.ReachableFromSegment).Select(static s => s.Port).Distinct().Order().ToArray();
        var routable = actual.Where(ListenerClassifier.GloballyRoutable).Select(static s => s.Port).Distinct().Order().ToArray();
        await report.Add(SmokeVerdict.Pass($"census of {section.Address}: {actual.Count} listening address/port pairs, {reachable.Length} reachable from the segment ({ListenerVerdict.Join(reachable)})")).ConfigureAwait(false);
        if (routable.Length > 0)
        {
            // WHY: Printed on every run, declared or not: a declaration says a listener is meant to be there, never that the edge keeps the internet off it.
            var edge = declared.EdgeAttested is { } date ? $"edge attested {date:yyyy-MM-dd} from off the line" : "edge NEVER attested: nobody has measured whether it denies";
            await report.Add(SmokeVerdict.Pass($"WARNING globally routable IPv6 ports {ListenerVerdict.Join(routable)}: the edge firewall is the only control in front, and no check reads it; {edge}")).ConfigureAwait(false);
        }

        if (declared.Reach)
        {
            findings.AddRange(await Reach(actual, reachable, ListenerVerdict.Pinned(actual, classifier), ct).ConfigureAwait(false));
        }

        foreach (var finding in findings)
        {
            await report.Add(SmokeVerdict.Fail($"{finding.Kind} {finding.Subject}: {finding.Detail}")).ConfigureAwait(false);
        }

        await report.Add(findings.Count > 0
            ? SmokeVerdict.Fail($"{findings.Count} finding(s); declare each in the census policy or take the listener away")
            : SmokeVerdict.Pass("every reachable listener is declared, and every declaration is live")).ConfigureAwait(false);
    }

    private async Task<IReadOnlyList<ListenerFinding>> Reach(IReadOnlySet<ListenerSocket> actual, int[] reachable, IReadOnlyList<int> pinned, CancellationToken ct)
    {
        var findings = new List<ListenerFinding>();
        foreach (var port in reachable.Concat(pinned))
        {
            var state = await ListenerProbe.Connect(section.Address, port, deadline, ct).ConfigureAwait(false);
            await report.Add(SmokeVerdict.Pass($"reachability from this host: {ListenerProbe.Label(section.Address, port)} {ListenerProbe.Describe(state)}")).ConfigureAwait(false);

            // WHY: Only the pinned direction is a finding: a segment port that does not answer can be v6-only, firewalled or between restarts, and none of those is an exposure.
            if (state == ListenerState.Open && pinned.Contains(port))
            {
                findings.Add(new("unpinned", ListenerProbe.Label(actual.First(s => s.Port == port).Address, port),
                    $"bound to loopback or the tailnet, yet port {port} answers from this host: the pin is not doing what the declaration says it does"));
            }
        }

        return findings;
    }
}
