using SharedKernel.Convergence;

namespace SharedKernel.Workstation;

/// <summary>Creates the guest, or starts it.</summary>
/// <param name="run">What the steps share.</param>
internal sealed class GuestMachineStep(GuestRun run) : GuestStep("machine", run)
{
    /// <inheritdoc />
    protected override async Task<StepObservation> Plan(CancellationToken cancellationToken)
    {
        var name = Run.Declaration.Name;
        if (Run.Network is not { } network)
        {
            return GuestRun.AfterBridge($"create and start the guest {name}");
        }

        var machine = await Run.Provider.Machine(cancellationToken).ConfigureAwait(false);
        return machine.State switch
        {
            GuestState.Running => StepObservation.Satisfied(),
            GuestState.Stopped => StepObservation.Changes([Elevated($"start the guest {name}", async token => await Run.Provider.Start(token).ConfigureAwait(false))]),
            GuestState.Incomplete => StepObservation.Blocked(
                $"The guest {name} is incomplete, because an earlier creation stopped part way. {Run.Provider.DeleteAdvice} Then run this command again."),
            _ => StepObservation.Changes([Elevated($"create and start the guest {name}", async token => await Create(network, token).ConfigureAwait(false))]),
        };
    }

    private async Task Create(GuestNetwork network, CancellationToken cancellationToken)
    {
        var key = await Run.Files.PublicKey(cancellationToken).ConfigureAwait(false) ?? throw new InvalidOperationException("The host has no SSH key for the guest.");
        await Run.Provider.Create(network, Run.Content!.Render(Run.Declaration, network, key), cancellationToken).ConfigureAwait(false);
    }
}
