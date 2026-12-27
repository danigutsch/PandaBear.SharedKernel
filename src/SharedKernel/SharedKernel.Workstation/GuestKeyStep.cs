using SharedKernel.Convergence;

namespace SharedKernel.Workstation;

/// <summary>Creates the key with which the host logs in to the guest. This program never reads the private key.</summary>
/// <param name="run">What the steps share.</param>
internal sealed class GuestKeyStep(GuestRun run) : GuestStep("key", run)
{
    private const string Program = "/usr/bin/ssh-keygen";

    /// <inheritdoc />
    protected override async Task<StepObservation> Plan(CancellationToken cancellationToken)
    {
        Run.Programs.Require(Program);
        return await Run.Files.PublicKey(cancellationToken).ConfigureAwait(false) is not null
            ? StepObservation.Satisfied()
            : StepObservation.Changes([StepGuard.Change($"create the SSH key {Run.Declaration.Access.Directory}/ssh_ed25519", ChangePrivilege.Unprivileged, Create)]);
    }

    private async Task Create(CancellationToken cancellationToken)
    {
        // WHY: This creates the directories closed to others and keeps them open and locked until the key is there. ssh-keygen never replaces a key without an answer.
        using var location = HomeLocation.Create(Run.Files.Key);
        await Run.Programs.Read(
            "The creation of the SSH key",
            [Program, "-q", "-t", "ed25519", "-N", string.Empty, "-C", $"guest-{Run.Declaration.Name}-host", "-f", Run.Files.KeyPath],
            cancellationToken).ConfigureAwait(false);
    }
}
