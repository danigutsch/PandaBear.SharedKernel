namespace SharedKernel.Inventory.Tool;

/// <summary>What the gates say for one service in both modes: the answer in the mode of the run and the answer once memory allows, or the reason that the facts cannot be placed.</summary>
/// <param name="Refusal">Why the facts cannot be placed in either mode, or <see langword="null"/>.</param>
/// <param name="Chosen">The answer in the mode of the run.</param>
/// <param name="Decided">The host once memory allows, which is what a decision names.</param>
internal sealed record PlacementDecision(string? Refusal, PlacementAdvice? Chosen, string? Decided)
{
    /// <summary>Applies the gates in both modes. A refusal in either mode fails the row, never the run.</summary>
    /// <param name="row">The facts of one service.</param>
    /// <param name="hosts">The host names.</param>
    /// <param name="mode">The mode of the run.</param>
    internal static PlacementDecision Of(PlacementFactsRow row, PlacementHosts hosts, PlacementMode mode)
    {
        if (row.Facts is null)
        {
            return new(row.Refusal, null, null);
        }

        var constrained = PlacementGates.Advise(row.Service, row.Facts, PlacementMode.Constrained, hosts);
        var unconstrained = PlacementGates.Advise(row.Service, row.Facts, PlacementMode.Unconstrained, hosts);
        var refusal = constrained.Refusal ?? unconstrained.Refusal;
        return refusal is not null ? new(refusal, null, null)
            : new(null, mode == PlacementMode.Constrained ? constrained : unconstrained, unconstrained.Host);
    }
}
