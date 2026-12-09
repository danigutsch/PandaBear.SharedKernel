namespace SharedKernel.Inventory.Tool;

/// <summary>A repository that the declaration deliberately leaves without branch protection.</summary>
/// <param name="Repository">The <c>owner/name</c> of the repository.</param>
/// <param name="Reason">Why the repository is exempt; an exemption without a reason is refused.</param>
internal sealed record ForgejoUnprotectedRepository(string Repository, string Reason);
