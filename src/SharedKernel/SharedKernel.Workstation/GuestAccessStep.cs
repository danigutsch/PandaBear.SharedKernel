using SharedKernel.Convergence;

namespace SharedKernel.Workstation;

/// <summary>
/// Reads the address of the bridge, derives every other address from it, and sets the rules of the network of the guest. It stops the run before
/// anything names an address that a route takes or that a present guest does not have.
/// </summary>
/// <param name="run">What the steps share.</param>
internal sealed class GuestAccessStep(GuestRun run) : GuestStep("access", run)
{
    /// <inheritdoc />
    protected override async Task<StepObservation> Plan(CancellationToken cancellationToken)
    {
        var settings = Run.Declaration.Network;
        if (await Run.Provider.BridgeAddress(cancellationToken).ConfigureAwait(false) is not { } address)
        {
            return GuestRun.AfterBridge("let the guest reach only the proxy, and only this host reach its SSH server");
        }

        var network = GuestNetwork.Parse(address, settings.GuestHostNumber);
        if (settings.Address is { } declared && GuestNetwork.Parse(declared, settings.GuestHostNumber) != network)
        {
            return StepObservation.Blocked(
                $"The bridge {settings.Bridge} has the address {UntrustedText.Shown(address)}, not the declared {declared}. Remove guestVm.network.address to keep the bridge, or remove the guest and the bridge.");
        }

        // WHY: This address also covers a bridge that this run created and one whose route is absent.
        var routes = await Run.Routes(cancellationToken).ConfigureAwait(false);
        if (routes.Conflict(settings.Bridge, network.Range) is { } conflict)
        {
            return StepObservation.Blocked($"{conflict} {GuestRangeStep.Advice}");
        }

        if (routes.Covering(settings.Bridge, network.Range) is { } note)
        {
            Run.Note(note);
        }

        // WHY: A guest keeps the address and the proxy that it was created with.
        var machine = await Run.Provider.Machine(cancellationToken).ConfigureAwait(false);
        if (machine.State is GuestState.Stopped or GuestState.Running && machine.Address != network.GuestAddress)
        {
            var held = machine.Address.Length == 0 ? "no address" : $"the address {UntrustedText.Shown(machine.Address)}";
            return StepObservation.Blocked(
                $"The guest {Run.Declaration.Name} has {held}, but the bridge {settings.Bridge} ({network.Range}) gives it {network.GuestAddress}. Create the guest again: {Run.Provider.DeleteAdvice} Then run this command again.");
        }

        Run.Network = network;
        return StepGuard.Planned(await Run.Provider.PlanRules(network, cancellationToken).ConfigureAwait(false));
    }
}
