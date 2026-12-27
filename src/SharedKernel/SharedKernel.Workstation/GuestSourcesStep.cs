using SharedKernel.Convergence;

namespace SharedKernel.Workstation;

/// <summary>Reads the files of the repository and the routes of the host, so that a problem with one of them stops the run before the first change.</summary>
/// <param name="run">What the steps share.</param>
internal sealed class GuestSourcesStep(GuestRun run) : GuestStep("sources", run)
{
    /// <inheritdoc />
    protected override async Task<StepObservation> Plan(CancellationToken cancellationToken)
    {
        if (!OperatingSystem.IsLinux())
        {
            return StepObservation.Blocked("This step needs Linux.");
        }

        Run.Content = await GuestContent.Read(Run.Root, Run.Declaration, cancellationToken).ConfigureAwait(false);
        return StepObservation.Satisfied();
    }
}
