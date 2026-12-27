using SharedKernel.Convergence;

namespace SharedKernel.Workstation;

/// <summary>Creates the bridge in a free range. A present bridge keeps its address, and must isolate the guest like a new one.</summary>
/// <param name="run">What the steps share.</param>
internal sealed class GuestBridgeStep(GuestRun run) : GuestStep("bridge", run)
{
    /// <inheritdoc />
    protected override async Task<StepObservation> Plan(CancellationToken cancellationToken)
    {
        if (await Run.Provider.BridgeAddress(cancellationToken).ConfigureAwait(false) is not null)
        {
            return await Run.Provider.BridgeProblem(cancellationToken).ConfigureAwait(false) is { } difference ? StepObservation.Blocked(difference) : StepObservation.Satisfied();
        }

        var settings = Run.Declaration.Network;
        var routes = await Run.Routes(cancellationToken).ConfigureAwait(false);
        if (Problem(settings, routes) is { } problem)
        {
            return StepObservation.Blocked(problem);
        }

        var place = settings.Address is null ? $"in a free range that {Run.Provider.Title} chooses" : $"at {settings.Address}";
        return StepObservation.Changes(
        [
            Elevated(
                $"create the bridge {settings.Bridge} {place}, without address translation, routing, IPv6, or a name server",
                async token => await Run.Provider.CreateBridge(token).ConfigureAwait(false)),
        ]);
    }

    private string? Problem(GuestNetworkSettings settings, HostRoutes routes)
    {
        if (settings.Address is null)
        {
            return Run.Provider.RangeProblem(routes);
        }

        return routes.Used(GuestNetwork.Parse(settings.Address, settings.GuestHostNumber).Range) is { } used
            ? $"guestVm.network.address {settings.Address} is not free, because {used} overlaps its range. The bridge {settings.Bridge} was not created. Declare a private /24 that no route touches."
            : null;
    }
}
