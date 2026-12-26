namespace SharedKernel.Forge;

/// <summary>A branch on the forge.</summary>
/// <param name="CommitId">The commit that the branch is at.</param>
/// <param name="RequiredContexts">The patterns of the checks that a merge into the branch requires; empty when it requires none.</param>
public sealed record ForgeBranch(string CommitId, IReadOnlyList<string> RequiredContexts);
