namespace SharedKernel.Inventory.Tool;

/// <summary>Every reason a restored instance serves nobody what it should, and what it did serve.</summary>
/// <param name="Failures">The reasons, empty when the restore passes.</param>
/// <param name="Drives">The number of drives the account was served, or -1 when it could not log in.</param>
/// <param name="Verified">The number of sentinel files whose content matched.</param>
internal sealed record OpenCloudRestoreVerdict(IReadOnlyList<string> Failures, int Drives, int Verified);
