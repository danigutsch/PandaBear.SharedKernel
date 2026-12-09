namespace SharedKernel.Inventory.Tool;

/// <summary>What one push says: which service reports and, for a result, whether it succeeded.</summary>
/// <param name="Service">The reporting service.</param>
/// <param name="Result"><c>success</c> or <c>failure</c> for a result, or <see langword="null"/> for the controller heartbeat.</param>
internal sealed record HeartbeatReport(string Service, string? Result);
