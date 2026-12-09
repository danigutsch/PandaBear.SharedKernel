namespace SharedKernel.Inventory.Tool;

/// <summary>One declared repository whose live rule or setting differs from the declaration.</summary>
/// <param name="Rule">The declaration.</param>
/// <param name="RuleName">The name of the live rule, or <see langword="null"/> for a repository setting.</param>
/// <param name="Differences">Each differing field with the declared and the live value.</param>
internal sealed record ForgejoChange(ForgejoRule Rule, string? RuleName, IReadOnlyList<string> Differences);
