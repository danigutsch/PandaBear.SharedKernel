using SharedKernel.Convergence;

namespace SharedKernel.Packages;

/// <summary>Installs the release assets that waited until the packages brought the program that decodes them.</summary>
/// <param name="externals">The step that left them.</param>
internal sealed class DeferredExternalAssetsStep(ExternalAssetsStep externals) : IConvergenceStep
{
    /// <inheritdoc />
    public string Name => "externals-decoded";

    /// <inheritdoc />
    public IReadOnlyList<string> Requires => ["packages"];

    /// <inheritdoc />
    public bool ChangesAreIndependent => true;

    /// <inheritdoc />
    public async Task<StepObservation> Observe(CancellationToken cancellationToken) =>
        await externals.ObserveDeferred(cancellationToken).ConfigureAwait(false);
}
