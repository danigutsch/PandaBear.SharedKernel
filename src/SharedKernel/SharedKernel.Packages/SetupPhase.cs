namespace SharedKernel.Packages;

/// <summary>One phase of the setup and the package manager it prepares or uses.</summary>
/// <param name="Kind">The phase.</param>
/// <param name="Observe">Reads what the phase needs. It changes nothing.</param>
/// <param name="Prepares">The manager whose packages must wait until every step of the phase succeeded.</param>
/// <param name="Uses">The manager that the steps install packages with.</param>
internal sealed record SetupPhase(
    PackageSetupPhase Kind,
    Func<CancellationToken, Task<SetupObservation>> Observe,
    PackageManagerKind? Prepares = null,
    PackageManagerKind? Uses = null)
{
    /// <summary>Returns the public description of <paramref name="step"/>.</summary>
    public PackageSetupStep Describe(SetupStep step) => new(Kind, step.Description, step.Privilege);
}
