namespace SharedKernel.Inventory.Tool;

/// <summary>What the probes proved about one subject, or each reason they could not.</summary>
/// <param name="Subject">Names who was probed and where.</param>
/// <param name="Success">Says what was proven; shown only when there are no findings.</param>
/// <param name="Findings">Each reason the subject is not proven; empty when proven.</param>
internal sealed record NtfyOutcome(string Subject, string Success, IReadOnlyList<string> Findings);
