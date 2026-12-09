namespace SharedKernel.Inventory.Tool;

/// <summary>One unit of pending work: the lines that describe it and the action that performs it.</summary>
/// <param name="Descriptions">The lines that name what differs.</param>
/// <param name="Apply">The action that converges it, or <see langword="null"/> when only a person may change it.</param>
internal sealed record JellyfinChange(IReadOnlyList<string> Descriptions, Func<CancellationToken, Task>? Apply);
