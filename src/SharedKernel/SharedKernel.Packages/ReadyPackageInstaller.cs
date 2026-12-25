using SharedKernel.Results;

namespace SharedKernel.Packages;

/// <summary>Refuses the packages of a manager whose sources are not as declared, so none comes from an undeclared or outdated source.</summary>
/// <param name="inner">Installs the packages of the other managers.</param>
/// <param name="unready">The managers whose sources are not as declared.</param>
internal sealed class ReadyPackageInstaller(IPackageChangeExecutor inner, IReadOnlySet<PackageManagerKind> unready) : IPackageChangeExecutor
{
    /// <summary>Returns the reason to leave out a change of <paramref name="manager"/>.</summary>
    public static string NotAttempted(PackageManagerKind manager) => manager == PackageManagerKind.Brew
        ? "not attempted, because Homebrew is not as declared."
        : $"not attempted, because the {PackageManagers.Id(manager)} sources are not as declared.";

    /// <inheritdoc />
    public async Task<Result> Apply(PackageManagerKind manager, PackageChange change, CancellationToken cancellationToken) => unready.Contains(manager)
        ? Result.Unavailable(NotAttempted(manager))
        : await inner.Apply(manager, change, cancellationToken).ConfigureAwait(false);
}
