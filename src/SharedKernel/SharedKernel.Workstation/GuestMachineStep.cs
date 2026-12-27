using SharedKernel.Convergence;

namespace SharedKernel.Workstation;

/// <summary>Creates the guest, or starts it. A present guest must be isolated like a new one.</summary>
/// <param name="run">What the steps share.</param>
internal sealed class GuestMachineStep(GuestRun run) : GuestStep("machine", run)
{
    /// <inheritdoc />
    protected override async Task<StepObservation> Plan(CancellationToken cancellationToken)
    {
        var name = Run.Declaration.Name;
        if (Run.Network is not { } network)
        {
            Note();
            return GuestRun.AfterBridge($"create and start the guest {name}");
        }

        var machine = await Run.Provider.Machine(cancellationToken).ConfigureAwait(false);
        if (machine.State == GuestState.Missing)
        {
            Note();
        }

        return machine switch
        {
            { State: GuestState.Running or GuestState.Stopped, Problem: { } problem } => StepObservation.Blocked(
                $"The guest {name} is not isolated like a new one: {problem}. Correct it with the client of {Run.Provider.Title}, or create the guest again: {Run.Provider.DeleteAdvice} Then run this command again."),
            { State: GuestState.Running } => StepObservation.Satisfied(),
            { State: GuestState.Stopped } => StepObservation.Changes([Elevated($"start the guest {name}", async token => await Run.Provider.Start(token).ConfigureAwait(false))]),
            { State: GuestState.Incomplete } => StepObservation.Blocked(
                $"The guest {name} is incomplete, because an earlier creation stopped part way. {Run.Provider.DeleteAdvice} Then run this command again."),
            _ => StepObservation.Changes([Elevated($"create and start the guest {name}", async token => await Create(network, token).ConfigureAwait(false))]),
        };
    }

    private void Note()
    {
        if (Run.Provider.ImageNote is { } note)
        {
            Run.Note(note);
        }
    }

    private async Task Create(GuestNetwork network, CancellationToken cancellationToken)
    {
        var key = await Run.Files.PublicKey(cancellationToken).ConfigureAwait(false) ?? throw new InvalidOperationException("The host has no SSH key for the guest.");
        await Run.Provider.Create(network, Run.Content!.Render(Run.Declaration, network, key), cancellationToken).ConfigureAwait(false);
    }
}
