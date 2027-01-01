using SharedKernel.Convergence;

namespace SharedKernel.Workstation;

/// <summary>Creates the storage of the guest on its block device, only while nothing uses the device and it carries no signature, and the volume that outlives the guest.</summary>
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
            GuestDevices devices = new(Run.Programs);
            if (Run.Declaration.Storage.Source is not null)
            {
                // WHY: The device of a volume may not exist before an earlier change of this run.
                await devices.RequireFree(device, cancellationToken).ConfigureAwait(false);
            }

            changes.Add(Elevated($"create the storage of {provider.Title} on {device}", async ct =>
            {
                await devices.RequireFree(device, ct).ConfigureAwait(false);
                await provider.CreateStorage(device, ct).ConfigureAwait(false);
            }));
        }

        if (!hasStorage || !await provider.HasPersistentVolume(cancellationToken).ConfigureAwait(false))
        {
            changes.Add(Elevated("create the persistent volume of the guest", async ct => await provider.CreatePersistentVolume(ct).ConfigureAwait(false)));
        }

        return StepGuard.Planned(changes);
    }
}
