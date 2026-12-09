namespace SharedKernel.Inventory.Tool;

/// <summary>What the gates answer for one service in one mode: a host and the gate that decided it, or the reason that the facts cannot be placed.</summary>
internal sealed class PlacementAdvice
{
    private PlacementAdvice()
    {
    }

    /// <summary>Gets the host, or <see langword="null"/> when the facts were refused.</summary>
    internal string? Host { get; private init; }

    /// <summary>Gets the gate that answered, or <see langword="null"/> when the facts were refused.</summary>
    internal string? Gate { get; private init; }

    /// <summary>Gets why the facts cannot be placed, or <see langword="null"/> when they were placed.</summary>
    internal string? Refusal { get; private init; }

    /// <summary>Creates an answer.</summary>
    /// <param name="host">The host.</param>
    /// <param name="gate">The gate that decided.</param>
    internal static PlacementAdvice Placed(string host, string gate) => new() { Host = host, Gate = gate };

    /// <summary>Creates a refusal, which is never resolved by guessing.</summary>
    /// <param name="reason">Why no host can be named.</param>
    internal static PlacementAdvice Refused(string reason) => new() { Refusal = reason };
}
