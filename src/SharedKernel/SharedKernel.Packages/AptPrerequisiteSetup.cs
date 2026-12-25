using SharedKernel.Processes;

namespace SharedKernel.Packages;

/// <summary>Installs the apt packages that provide package managers, before any manager is read.</summary>
/// <param name="packages">The declared packages.</param>
/// <param name="observer">Runs the read-only programs.</param>
/// <param name="installer">Installs one package.</param>
internal sealed class AptPrerequisiteSetup(IReadOnlyList<PackageRequirement> packages, IProcessRunner observer, SystemPackageInstaller installer)
{
    /// <summary>Lists the packages that are not installed.</summary>
    public async Task<SetupObservation> Observe(CancellationToken cancellationToken)
    {
        if (packages.Count == 0)
        {
            return SetupObservation.Nothing;
        }

        var missing = await new AptBootstrap(observer, observer).Plan(PackageSet.Create(packages).Value, cancellationToken).ConfigureAwait(false);
        return missing.IsFailure
            ? SetupObservation.Unknown(missing.ErrorDetails!.Detail)
            : new SetupObservation(
                [.. missing.Value.Select(change => new SetupStep(
                    $"install the apt package {change.Requirement.Name}",
                    PackageChangePrivilege.Elevated,
                    async token => await installer.Apply(PackageManagerKind.Apt, change, token).ConfigureAwait(false)))],
                []);
    }
}
