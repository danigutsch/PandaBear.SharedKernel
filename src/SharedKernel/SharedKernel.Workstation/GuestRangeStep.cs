using SharedKernel.Convergence;

namespace SharedKernel.Workstation;

/// <summary>Checks the routes of a present bridge without the rights of root, so that a known conflict stops the run before the first change.</summary>
/// <param name="run">What the steps share.</param>
internal sealed class GuestRangeStep(GuestRun run) : GuestStep("range", run)
{
    /// <summary>What to do about a route that takes the traffic of the bridge.</summary>
    public const string Advice = "Remove that route, or remove the guest and the bridge and create them in another range.";

    /// <inheritdoc />
    protected override async Task<StepObservation> Plan(CancellationToken cancellationToken)
    {
        var routes = await Run.Routes(cancellationToken).ConfigureAwait(false);
        return routes.Conflict(Run.Declaration.Network.Bridge) is { } conflict ? StepObservation.Blocked($"{conflict} {Advice}") : StepObservation.Satisfied();
    }
}
