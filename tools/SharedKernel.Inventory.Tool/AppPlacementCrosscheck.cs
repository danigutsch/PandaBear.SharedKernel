namespace SharedKernel.Inventory.Tool;

/// <summary>
/// Reconciles the placement of each service with the other places that assert where it runs. The placement check walks the observed apps, so a service
/// that has moved and is no longer one of them is never visited; this walks the declared placements instead, which is the one declaration that a move edits
/// rather than deletes.
/// </summary>
/// <remarks>A second stack on the standby host is not evidence of a move: a service may run a deliberate second instance there, so the stack list is read
/// only as a requirement of a moved placement and never as a contradiction of the others.</remarks>
internal static class AppPlacementCrosscheck
{
    /// <summary>Returns one verdict for each declared placement.</summary>
    internal static IEnumerable<SmokeVerdict> Run(PlacementRules rules, AppAccessObservation observation)
    {
        foreach (var (name, placement) in rules.Assignments)
        {
            var text = PolicyNodes.Text(placement);
            var label = $"placement-crosscheck {name}";
            if (text is not null && rules.Rules.TryGetValue(text, out var rule) && rule == PlacementRule.Moved)
            {
                var missing = Missing(name, observation);
                yield return missing.Count == 0
                    ? SmokeVerdict.Pass($"{label}: placement={text}")
                    : SmokeVerdict.Fail($"{label}: '{name}' is placed on the standby but {string.Join("; ", missing)}");
            }
            else if (!observation.Active.Contains(name))
            {
                yield return SmokeVerdict.Fail($"{label}: '{name}' is placed {PolicyNodes.Brief(placement)} but is absent from the observed active apps; a service the site does not run is either moved or a stale row");
            }
            else
            {
                yield return SmokeVerdict.Pass($"{label}: placement={text}");
            }
        }
    }

    private static List<string> Missing(string name, AppAccessObservation observation)
    {
        var missing = new List<string>();
        if (observation.Active.Contains(name))
        {
            missing.Add("still actively managed in the observed apps");
        }

        if (!observation.StandbyStacks.Contains(name))
        {
            missing.Add("absent from the standby stacks");
        }

        if (!observation.StandbyExposed.Contains(name))
        {
            missing.Add("no standby access policy entry names its stack");
        }

        if (observation.ReplicationPrimaries.Contains(name))
        {
            missing.Add("still listed as a replication primary; moving a replication primary reverses the stream");
        }

        return missing;
    }
}
