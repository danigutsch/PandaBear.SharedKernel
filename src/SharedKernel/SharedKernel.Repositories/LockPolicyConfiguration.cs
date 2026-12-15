namespace SharedKernel.Repositories;

/// <summary>
/// The lock file policy of the consumer configuration.
/// </summary>
/// <param name="ExemptProjects">The repository-relative project files that keep no <c>packages.lock.json</c>.</param>
/// <param name="RuntimeIdentifiers">The projects whose closure must lock runtime identifiers.</param>
/// <param name="RetentionScope">Path patterns of the projects whose lock file must add a package that no other lock file covers, or none for every library.</param>
public sealed record LockPolicyConfiguration(
    IReadOnlyList<string> ExemptProjects,
    IReadOnlyList<LockRuntimeIdentifierRule> RuntimeIdentifiers,
    IReadOnlyList<string> RetentionScope);
