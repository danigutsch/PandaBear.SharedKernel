namespace SharedKernel.SiteAppHost.Testing;

/// <summary>Owns the isolated bridge, persistent storage, new peers and retained writer.</summary>
internal sealed class SyncthingTrial : IAsyncDisposable
{
    /// <summary>Names the private handover from the CI service owner to the native test process.</summary>
    public const string ConnectionVariable = "SHAREDKERNEL_TESTING_SYNCTHING_CONNECTION";
    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("site-syncthing-");
    private readonly SyncthingRuntime _runtime = new("st-" + Guid.NewGuid().ToString("N"));

    /// <summary>Gets the service names under test.</summary>
    public static IReadOnlyList<string> Containers { get; } = ["amber-sync", "indigo-sync", "retained-sync"];

    /// <summary>Starts peers with independent identities and an incorrect initial pin on the first peer.</summary>
    /// <exception cref="InvalidOperationException">The untrusted peer exchanged protected content, or a replaced peer kept its container.</exception>
    public async Task<string> Prepare(CancellationToken ct)
    {
        await _runtime.Prepare(ct);
        var amber = await SyntheticSyncIdentity.Generate(_runtime, ct);
        var indigo = await SyntheticSyncIdentity.Generate(_runtime, ct);
        var stranger = await SyntheticSyncIdentity.Generate(_runtime, ct);
        var site = await SyncthingTestSite.Site(_runtime, amber, indigo, ct);
        var wrong = site.Replace("deviceId: " + indigo.DeviceId + "\n        address:", "deviceId: " + stranger.DeviceId + "\n        address:", StringComparison.Ordinal)
            .Replace("devices: [" + indigo.DeviceId + "]", "devices: [" + stranger.DeviceId + "]", StringComparison.Ordinal);
        var amberDirectory = Path.Join(_root.FullName, "amber");
        var indigoDirectory = Path.Join(_root.FullName, "indigo");
        var storage = await _runtime.Storage("retained", ct);
        var (unpinned, mismatched) = await SyncthingRefusals.Start(_runtime, amber, indigo, storage, ct);
        await File.WriteAllTextAsync(Path.Join(_root.FullName, "rejected-site.yaml"), wrong, ct);
        await SyncthingTestSite.Publish(amberDirectory, wrong, "amber", ct);
        await SyncthingTestSite.Publish(indigoDirectory, site, "indigo", ct);
        var first = await _runtime.Start("amber", amberDirectory, amber.Parameters("AMBER"), ct);
        var second = await _runtime.Start("indigo", indigoDirectory, indigo.Parameters("INDIGO"), ct);
        await SyncthingObservation.Ready(_runtime, first, amber.DeviceId, ct);
        await SyncthingObservation.Ready(_runtime, second, indigo.DeviceId, ct);
        await SyncthingObservation.Write(_runtime, first, "incoming/from-amber", "amber-version-one", ct);
        await SyncthingObservation.Write(_runtime, second, "shared/from-indigo", "indigo-version-one", ct);
        await SyncthingObservation.Eventually(async () =>
        {
            var pending = await _runtime.Execute(["exec", first, "syncthing", "cli", "--home=/dev/shm/site-syncthing", "show", "pending", "devices"], null, ct);
            return pending.ExitCode == 0 && System.Text.Json.Nodes.JsonNode.Parse(pending.StandardOutput)?[indigo.DeviceId] is not null;
        }, ct);
        if (await SyncthingObservation.Digest(_runtime, first, "incoming/from-indigo", ct) is not null
            || await SyncthingObservation.Digest(_runtime, second, "shared/from-amber", ct) is not null)
        {
            throw new InvalidOperationException("The untrusted peer exchanged protected content.");
        }

        await SyncthingTestSite.Publish(amberDirectory, site, "amber", ct);
        var corrected = await _runtime.Replace("amber", amberDirectory, amber.Parameters("AMBER"), ct);
        await SyncthingObservation.Matches(_runtime, corrected, "incoming/from-indigo", "indigo-version-one", ct);
        await SyncthingObservation.Matches(_runtime, second, "shared/from-amber", "amber-version-one", ct);
        var replacementAmber = await _runtime.Replace("amber", amberDirectory, amber.Parameters("AMBER"), ct);
        var replacementIndigo = await _runtime.Replace("indigo", indigoDirectory, indigo.Parameters("INDIGO"), ct);
        if (replacementAmber == corrected || replacementIndigo == second)
        {
            throw new InvalidOperationException("Both peers must have new native container IDs after replacement.");
        }

        await SyncthingObservation.Ready(_runtime, replacementAmber, amber.DeviceId, ct);
        await SyncthingObservation.Ready(_runtime, replacementIndigo, indigo.DeviceId, ct);
        await RetainedSyncthingFixture.Prepare(_runtime, Path.Join(_root.FullName, "retained-writer"), stranger, ct);
        return new SyncthingDeployment(_runtime, _root.FullName, replacementAmber, replacementIndigo, unpinned, mismatched).HandOver();
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        try
        {
            await _runtime.Stop();
        }
        finally
        {
            _root.Delete(recursive: true);
        }
    }
}
