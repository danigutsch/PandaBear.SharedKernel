namespace SharedKernel.Inventory.Tool;

/// <summary>Where the site says a service runs today, and which kind of statement that is.</summary>
/// <param name="Host">The host the declaration puts the service on.</param>
/// <param name="Source">The label of the declaration that said so, for a conflict.</param>
/// <param name="Movable">Whether nothing pins the service and it is still here, so a different answer is advice and not drift.</param>
/// <param name="Planned">Whether the statement is a decision about a service that runs nowhere yet.</param>
/// <param name="Conflict">What a second declaration said differently, or <see langword="null"/>.</param>
internal sealed record PlacementDeclared(string Host, string Source, bool Movable, bool Planned, string? Conflict = null);
