namespace SharedKernel.Packages;

/// <summary>Applies phases one after another and records every attempt.</summary>
/// <param name="allowElevation">Whether elevated steps may run.</param>
internal sealed class SetupPhaseRun(bool allowElevation)
{
    private readonly List<PackageSetupStepExecution> _executions = [];
    private readonly HashSet<PackageManagerKind> _unready = [];

    /// <summary>Gets the attempts so far, in order.</summary>
    public IReadOnlyList<PackageSetupStepExecution> Executions => _executions;

    /// <summary>Gets the managers whose sources are not as declared.</summary>
    public IReadOnlySet<PackageManagerKind> Unready => _unready;

    /// <summary>Observes a phase and applies its pending steps. A failed or refused step does not stop the next one.</summary>
    public async Task Apply(SetupPhase phase, CancellationToken cancellationToken)
    {
        var observation = await phase.Observe(cancellationToken).ConfigureAwait(false);
        var succeeded = observation.Problems.Count == 0;
        foreach (var step in observation.Steps)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var execution = await ApplyStep(phase, step, cancellationToken).ConfigureAwait(false);
            succeeded &= execution.Outcome == PackageChangeOutcome.Applied;
            _executions.Add(execution);
        }

        if (!succeeded && phase.Prepares is { } manager)
        {
            _unready.Add(manager);
        }
    }

    private async Task<PackageSetupStepExecution> ApplyStep(SetupPhase phase, SetupStep step, CancellationToken cancellationToken)
    {
        var described = phase.Describe(step);
        if (step.Privilege == PackageChangePrivilege.Elevated && !allowElevation)
        {
            return new PackageSetupStepExecution(described, PackageChangeOutcome.ElevationDenied, "Elevation was not approved for this step.");
        }

        if (phase.Uses is { } manager && _unready.Contains(manager))
        {
            return new PackageSetupStepExecution(described, PackageChangeOutcome.Failed, ReadyPackageInstaller.NotAttempted(manager));
        }

        try
        {
            var result = await step.Apply(cancellationToken).ConfigureAwait(false);
            return result.IsSuccess
                ? new PackageSetupStepExecution(described, PackageChangeOutcome.Applied, null)
                : new PackageSetupStepExecution(described, PackageChangeOutcome.Failed, result.ErrorDetails?.Detail);
        }
        catch (Exception exception) when (exception is InvalidOperationException or IOException or UnauthorizedAccessException or TimeoutException)
        {
            return new PackageSetupStepExecution(described, PackageChangeOutcome.Failed, exception.Message);
        }
    }
}
