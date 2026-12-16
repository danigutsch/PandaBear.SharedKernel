namespace SharedKernel.Repositories;

/// <summary>
/// A project whose restore closure must keep lock files for runtime identifiers, such as a self-contained migration bundle.
/// </summary>
/// <param name="Project">The repository-relative project file of the root of the closure.</param>
/// <param name="RuntimeIdentifiers">The runtime identifiers, such as <c>linux-x64</c>, that the lock file of each locked project in the closure must cover.</param>
public sealed record LockRuntimeIdentifierRule(string Project, IReadOnlyList<string> RuntimeIdentifiers);
