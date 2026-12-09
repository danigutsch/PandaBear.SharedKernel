namespace SharedKernel.Inventory.Tool;

/// <summary>The outcome of checking one service: where it is declared, where its facts put it, and whether the two agree.</summary>
internal sealed class PlacementResult
{
    /// <summary>Gets the service name.</summary>
    internal required string Service { get; init; }

    /// <summary>Gets the declared host, or <see langword="null"/> when nothing declares the service.</summary>
    internal string? Declared { get; init; }

    /// <summary>Gets the host the facts put the service on in the mode of the run, or <see langword="null"/> when the facts were refused.</summary>
    internal string? Advised { get; init; }

    /// <summary>Gets the gate that decided, or <see langword="null"/> when the facts were refused.</summary>
    internal string? Gate { get; init; }

    /// <summary>Gets a value indicating whether the declaration and the facts agree, or disagree in a way the declaration allows.</summary>
    internal bool Ok { get; init; }

    /// <summary>Gets a value indicating whether the service is reported as a move: advice, or a decided move that waits for its cutover.</summary>
    internal bool MoveCandidate { get; init; }

    /// <summary>Gets a value indicating whether a decision waits for memory during a rollback.</summary>
    internal bool Held { get; init; }

    /// <summary>Gets the destination of a pending move, or <see langword="null"/>.</summary>
    internal string? PendingMove { get; init; }

    /// <summary>Gets why the service fails, or <see langword="null"/>.</summary>
    internal string? Error { get; init; }
}
