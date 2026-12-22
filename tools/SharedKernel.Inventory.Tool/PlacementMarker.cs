namespace SharedKernel.Inventory.Tool;

/// <summary>Judges a pending move: a decision to move a service that waits for a live cutover. The declaration follows the service's real owner, so it moves only when the service does.</summary>
internal static class PlacementMarker
{
    /// <summary>Judges one marker.</summary>
    /// <param name="known">The result so far, with the advised host and the gate.</param>
    /// <param name="row">Where the service is declared.</param>
    /// <param name="target">The destination that the marker names.</param>
    /// <param name="decided">The host once memory allows.</param>
    /// <param name="mode">The mode of the run.</param>
    public static PlacementResult Judge(PlacementResult known, PlacementDeclared row, string target, string decided, PlacementMode mode)
    {
        var service = known.Service;
        if (row.Planned)
        {
            // WHY: A planned service runs nowhere; its declared host IS the decision, so a marker could only hide a wrong one.
            return Fail(known, $"{service} is planned and runs nowhere, so there is nothing for pending_move to move - declare the planned host instead");
        }

        if (row.Host == target)
        {
            // WHY: The move landed. A marker that outlives its move would excuse the next real drift on this service.
            return Fail(known, $"{service} is already declared on {target}, the host its pending_move names; the move is done, drop the marker");
        }

        if (known.Advised == target)
        {
            return With(known, move: true);
        }

        // WHY: Rolled back to constrained: memory puts it back where it runs, and the decision is still the destination. Held, not erased.
        return mode == PlacementMode.Constrained && known.Advised == row.Host && decided == target
            ? With(known, held: true)
            : Fail(known, $"{service}: pending_move names {target}, but its facts put it on {known.Advised} in {PlacementModes.Name(mode)} and on {decided} once memory allows - nothing would act on the marker");
    }

    private static PlacementResult Fail(PlacementResult known, string error) => Build(known, false, false, false, error);

    private static PlacementResult With(PlacementResult known, bool move = false, bool held = false) => Build(known, true, move, held, null);

    private static PlacementResult Build(PlacementResult known, bool ok, bool move, bool held, string? error)
        => new() { Service = known.Service, Declared = known.Declared, Advised = known.Advised, Gate = known.Gate, PendingMove = known.PendingMove, Ok = ok, MoveCandidate = move, Held = held, Error = error };
}
