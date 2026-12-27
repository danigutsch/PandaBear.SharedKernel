using SharedKernel.Convergence;

namespace SharedKernel.Workstation;

/// <summary>Creates the storage of the guest on its block device, only while the device carries no signature, and the volume that outlives the guest.</summary>
/// <param name="run">What the steps share.</param>
internal sealed class GuestStorageStep(GuestRun run) : GuestStep("storage", run)
{
    /// <inheritdoc />
    protected override async Task<StepObservation> Plan(CancellationToken cancellationToken)
    {
        var provider = Run.Provider;
        Run.Programs.Require([.. provider.Programs, GuestPrograms.Signatures]);
        var hasStorage = await provider.HasStorage(cancellationToken).ConfigureAwait(false);
        List<PlannedChange> changes = [];
        if (!hasStorage)
        {
            var device = Run.Declaration.Storage.Device;
            changes.Add(Elevated($"create the storage of {provider.Title} on {device}", async token =>
            {
                await Run.Programs.RequireBlank(device, token).ConfigureAwait(false);
                await provider.CreateStorage(device, token).ConfigureAwait(false);
            }));
        }

        if (!hasStorage || !await provider.HasPersistentVolume(cancellationToken).ConfigureAwait(false))
        {
            changes.Add(Elevated("create the persistent volume of the guest", async token => await provider.CreatePersistentVolume(token).ConfigureAwait(false)));
        }

        return StepGuard.Planned(changes);
    }
}
