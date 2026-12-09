namespace SharedKernel.Inventory.Tool;

/// <summary>An exception to a rule that a declaration grants, which always carries the reason, so that an allow-list does not outlive what justified it unnoticed.</summary>
/// <param name="Name">What is excepted: a repository, or the name of a directory.</param>
/// <param name="Reason">Why the exception exists.</param>
internal sealed record ImageAllowance(string Name, string Reason);
