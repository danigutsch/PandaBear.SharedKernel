using SharedKernel.Results;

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

    /// <summary>Creates the error of a run that stopped while <c>sudo</c> still has its cached credentials.</summary>
    /// <param name="detail">Why <c>sudo</c> did not forget them.</param>
    /// <param name="cause">Why the run stopped.</param>
    public static InvalidOperationException CredentialsStay(string? detail, Exception cause) =>
        new($"The run stopped, and sudo did not forget its cached credentials: {detail} Run sudo -k. The run stopped because of this: {cause.Message}", cause);

    /// <summary>
    /// Runs elevated work and then removes the cached credentials, also when the work is canceled or fails. When they stay after work
    /// that ended, that is recorded, and the rest of the run must not start.
    /// </summary>
    /// <param name="work">The elevated work.</param>
    /// <param name="end">Removes the cached credentials.</param>
    /// <returns>Whether the rest of the run can start.</returns>
    /// <exception cref="InvalidOperationException">The work was canceled or failed, and the credentials stay.</exception>
    public async Task<bool> Elevated(Func<Task> work, Func<CancellationToken, Task<Result>> end)
    {
        try
        {
            await work().ConfigureAwait(false);
        }
        catch (Exception exception)
        {
            // WHY: The canceled token of the run would stop sudo -k too, and the credentials would stay for any later program.
            var forgotten = await end(CancellationToken.None).ConfigureAwait(false);
            if (forgotten.IsSuccess)
            {
                throw;
            }

            throw CredentialsStay(forgotten.ErrorDetails.Detail, exception);
        }

        var ended = await end(CancellationToken.None).ConfigureAwait(false);
        if (ended.IsFailure)
        {
            var step = new PackageSetupStep(PackageSetupPhase.Elevation, "make sudo forget its cached credentials", PackageChangePrivilege.Unprivileged);
            _executions.Add(new PackageSetupStepExecution(step, PackageChangeOutcome.Failed, ended.ErrorDetails.Detail));
        }

        return ended.IsSuccess;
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
