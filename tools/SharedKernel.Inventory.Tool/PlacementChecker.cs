namespace SharedKernel.Inventory.Tool;

/// <summary>Applies the gates to every service that the site declares and fails each one that sits where its own facts do not put it. A new service cannot be placed silently, and a placement cannot drift from its reason.</summary>
internal static class PlacementChecker
{
    /// <summary>Checks every declared service, then every row of facts that nothing declares.</summary>
    /// <param name="declaration">The declaration.</param>
    /// <param name="mode">The mode of the run. It has no default, deliberately: a check that never received the mode would silently answer as constrained.</param>
    public static IReadOnlyList<PlacementResult> Run(PlacementDeclaration declaration, PlacementMode mode)
    {
        var results = new List<PlacementResult>();
        foreach (var service in declaration.Declared.Keys.Order(StringComparer.Ordinal))
        {
            results.Add(Declared(service, declaration, mode));
        }

        // WHY: Rows nothing declares still have to be facts the gates can read: a proposal is decided before it is built, so a contradiction in it is a
        // failure now, not when someone finally declares it.
        foreach (var service in declaration.Facts.Keys.Where(name => !declaration.Declared.ContainsKey(name)).Order(StringComparer.Ordinal))
        {
            if (Undeclared(declaration.Facts[service], declaration.Hosts, mode) is { } result)
            {
                results.Add(result);
            }
        }

        return results;
    }

    private static PlacementResult Declared(string service, PlacementDeclaration declaration, PlacementMode mode)
    {
        var row = declaration.Declared[service];
        if (!declaration.Facts.TryGetValue(service, out var facts))
        {
            return Failed(service, row.Host, $"{service} declares a host but no placement facts");
        }

        if (row.Conflict is not null)
        {
            return Failed(service, row.Host, $"{service}: {row.Conflict}");
        }

        var decision = PlacementDecision.Of(facts, declaration.Hosts, mode);
        if (decision.Refusal is not null)
        {
            return Failed(service, row.Host, decision.Refusal);
        }

        var known = new PlacementResult { Service = service, Declared = row.Host, Advised = decision.Chosen!.Host, Gate = decision.Chosen.Gate, PendingMove = facts.Facts!.PendingMove };
        return facts.Facts.PendingMove is { } target
            ? PlacementMarker.Judge(known, row, target, decision.Decided!, mode)
            : Agreement(known, row, decision.Decided!, mode);
    }

    private static PlacementResult Agreement(PlacementResult known, PlacementDeclared row, string decided, PlacementMode mode)
        => known.Advised == row.Host ? Copy(known, ok: true)
            // WHY: A planned row is a decision about a service that does not run yet; during a rollback it waits for memory instead of failing.
            : row.Planned && mode == PlacementMode.Constrained && decided == row.Host ? Copy(known, ok: true, held: true)
            // WHY: Movable is the declared class for "nothing pins it and it is still here": the report says so out loud without failing a tree that never claimed otherwise.
            : row.Movable ? Copy(known, ok: true, move: true)
            : Copy(known, error: $"{known.Service} is declared on {row.Host} but its facts put it on {known.Advised} (gate {known.Gate})");

    private static PlacementResult? Undeclared(PlacementFactsRow row, PlacementHosts hosts, PlacementMode mode)
    {
        var decision = PlacementDecision.Of(row, hosts, mode);
        if (decision.Refusal is not null)
        {
            return Failed(row.Service, null, decision.Refusal);
        }

        var facts = row.Facts!;
        var error = !facts.Proposal ? $"{row.Service} has placement facts but nothing declares it and it is not a proposal - a stale row"
            : facts.PendingMove is not null ? $"{row.Service} is a proposal and runs nowhere, so there is nothing for pending_move to move"
            : null;
        return error is null ? null : new PlacementResult { Service = row.Service, Advised = decision.Chosen!.Host, Gate = decision.Chosen.Gate, Error = error };
    }

    private static PlacementResult Failed(string service, string? declared, string? error)
        => new() { Service = service, Declared = declared, Error = error };

    private static PlacementResult Copy(PlacementResult known, bool ok = false, bool move = false, bool held = false, string? error = null)
        => new() { Service = known.Service, Declared = known.Declared, Advised = known.Advised, Gate = known.Gate, PendingMove = known.PendingMove, Ok = ok, MoveCandidate = move, Held = held, Error = error };
}
