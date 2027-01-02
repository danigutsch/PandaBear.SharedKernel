using SharedKernel.Forge;

namespace SharedKernel.Repositories;

/// <summary>
/// The consumer policy in <c>.config/sharedkernel-repo.json</c>.
/// </summary>
/// <param name="Version">Format version; only <c>1</c> is supported.</param>
/// <param name="LicenseExceptions">The license exceptions that <c>dependency verify-license-exceptions</c> verifies, if any.</param>
/// <param name="Links">The documentation files that <c>verify-links</c> scans, if any.</param>
/// <param name="Gherkin">The feature files and rules that <c>verify-gherkin</c> checks, if any.</param>
/// <param name="Labels">The repository labels that <c>github sync-labels</c> creates and updates, if any.</param>
/// <param name="Baseline">The files that <c>baseline verify</c> and <c>baseline apply</c> manage, if any.</param>
/// <param name="LockExemptProjects">
/// The solution projects, as repository-relative project file paths, that keep no <c>packages.lock.json</c>, which
/// <c>dependency snapshot</c> then does not require. A project that is not listed must still have a lock file.
/// </param>
/// <param name="TargetFrameworks">The target framework policy that <c>verify-target-frameworks</c> checks the projects against, if any.</param>
/// <param name="References">The tracked text files that <c>verify-references</c> scans for issue and pull request references, if any.</param>
/// <param name="LockRuntimeIdentifiers">The projects whose closure must lock the given runtime identifiers, which <c>release verify-lock-coverage</c> checks, if any.</param>
/// <param name="LockRetentionScope">Path patterns of the projects whose lock file must add a package that no other lock file covers; every library when absent.</param>
/// <param name="AnalyzerPolicy">The analyzer rules that <c>verify-analyzer-policy</c> keeps enforced, if any.</param>
/// <param name="BranchProtection">What <c>github sync-settings</c> requires of a change to the default branch, if any.</param>
internal sealed record ConsumerConfiguration(
    int Version,
    LicenseExceptionConfiguration? LicenseExceptions = null,
    LinkConfiguration? Links = null,
    GherkinConfiguration? Gherkin = null,
    IReadOnlyList<RepositoryLabel>? Labels = null,
    BaselineConfiguration? Baseline = null,
    IReadOnlyList<string>? LockExemptProjects = null,
    TargetFrameworkConfiguration? TargetFrameworks = null,
    ReferenceConfiguration? References = null,
    AnalyzerPolicyConfiguration? AnalyzerPolicy = null,
    IReadOnlyList<LockRuntimeIdentifierRule>? LockRuntimeIdentifiers = null,
    string[]? LockRetentionScope = null,
    BranchProtection? BranchProtection = null);
