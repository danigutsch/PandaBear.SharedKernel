using System.ComponentModel;
using System.Runtime.Versioning;

namespace SharedKernel.Backups.Restic;

/// <summary>
/// Checks the declared backups with the pinned restic. No check writes to a repository. Messages hold no secret, no output of restic, and no
/// content of a file.
/// </summary>
[SupportedOSPlatform("linux")]
public sealed class BackupVerifier
{
    /// <summary>The message for a machine without a backup. The reason stays in the encrypted inventory.</summary>
    private const string DormantMessage = "The machine is declared dormant.";

    private readonly string _root;
    private readonly BackupsConfiguration _configuration;
    private readonly BackupHost _host;
    private readonly BackupTargets _targets;
    private readonly SnapshotCheck _snapshots;

    /// <summary>Creates the verifier.</summary>
    /// <param name="root">The repository root, which the inventory of the fleet and the files of <c>equalsFile</c> are relative to.</param>
    /// <param name="configuration">The configuration.</param>
    /// <param name="host">The host.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    public BackupVerifier(string root, BackupsConfiguration configuration, BackupHost host)
    {
        ArgumentNullException.ThrowIfNull(root);
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentNullException.ThrowIfNull(host);
        _root = root;
        _configuration = configuration;
        _host = host;
        _targets = new BackupTargets(configuration, host);
        _snapshots = new SnapshotCheck(host, root, [.. configuration.Sources.Select(source => BackupRules.ResolveHome(source.Root, host.Home))]);
    }

    /// <summary>Checks the age of the latest snapshot of every declared source of the current machine.</summary>
    /// <param name="cancellationToken">Cancels the check.</param>
    /// <returns>One finding for each source, or one that refuses the whole check.</returns>
    public async Task<IReadOnlyList<BackupFinding>> CheckSources(CancellationToken cancellationToken) =>
        await WithRestic(
            "sources",
            async restic =>
            {
                List<BackupFinding> findings = [];
                foreach (var source in _configuration.Sources)
                {
                    findings.AddRange(await Guard(
                        source.Name,
                        async () => await _snapshots.Check(restic, await _targets.Find(source, cancellationToken).ConfigureAwait(false), cancellationToken).ConfigureAwait(false)).ConfigureAwait(false));
                }

                return findings.Count > 0 ? findings : throw new InvalidOperationException($"{BackupsConfiguration.RelativePath} declares no sources.");
            },
            cancellationToken).ConfigureAwait(false);

    /// <summary>
    /// Checks the age of the latest snapshot of every machine of the inventory. The local credentials are used for a machine only when they
    /// belong to its account on the same server; the vault program supplies the others.
    /// </summary>
    /// <param name="cancellationToken">Cancels the check.</param>
    /// <returns>One finding for each machine, or one that refuses the whole check.</returns>
    public async Task<IReadOnlyList<BackupFinding>> CheckFleet(CancellationToken cancellationToken) =>
        await WithRestic(
            "fleet",
            async restic =>
            {
                var fleet = Fleet();
                var inventory = await FleetInventory.Read(_root, fleet, _host, cancellationToken).ConfigureAwait(false);
                List<BackupFinding> findings = [];
                foreach (var machine in inventory.Machines)
                {
                    findings.AddRange(await Guard(
                        machine.Name,
                        async () => machine.Repository is null
                            ? [new BackupFinding(machine.Name, BackupVerdict.Dormant, DormantMessage)]
                            : await _snapshots.Check(restic, await _targets.Find(machine, inventory, fleet, null, cancellationToken).ConfigureAwait(false), cancellationToken).ConfigureAwait(false))
                        .ConfigureAwait(false));
                }

                return findings;
            },
            cancellationToken).ConfigureAwait(false);

    /// <summary>Restores the declared files of a source into a new private directory, compares them, and removes the directory.</summary>
    /// <param name="name">The name of the source.</param>
    /// <param name="snapshotId">The full ID of the snapshot, or <see langword="null"/> for the latest.</param>
    /// <param name="cancellationToken">Cancels the proof.</param>
    /// <returns>A finding for the snapshot, and one for each declared file when it was restored.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> is <see langword="null"/>.</exception>
    public async Task<IReadOnlyList<BackupFinding>> ProveSource(string name, string? snapshotId, CancellationToken cancellationToken) =>
        await ProveSource(name, snapshotId, new RestoreOutput(), cancellationToken).ConfigureAwait(false);

    /// <summary>Restores the declared files of a source and compares them.</summary>
    /// <param name="name">The name of the source.</param>
    /// <param name="snapshotId">The full ID of the snapshot, or <see langword="null"/> for the latest.</param>
    /// <param name="restoreOutput">Where the restored files go, and whether they are kept.</param>
    /// <param name="cancellationToken">Cancels the proof.</param>
    /// <returns>A finding for the snapshot, and one for each declared file when it was restored.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> or <paramref name="restoreOutput"/> is <see langword="null"/>.</exception>
    public async Task<IReadOnlyList<BackupFinding>> ProveSource(
        string name, string? snapshotId, RestoreOutput restoreOutput, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(restoreOutput);
        var source = _configuration.Sources.FirstOrDefault(source => source.Name == name);
        return source?.Proofs is { Count: > 0 } proofs
            ? await WithRestic(
                name,
                async restic => await _snapshots.Prove(restic, await _targets.Find(source, cancellationToken).ConfigureAwait(false), proofs, snapshotId, restoreOutput, cancellationToken).ConfigureAwait(false),
                cancellationToken).ConfigureAwait(false)
            : [Refused(name, $"{BackupsConfiguration.RelativePath} declares no source of this name with proofs.")];
    }

    /// <summary>Restores the declared files of a machine of the fleet into a new private directory, compares them, and removes the directory.</summary>
    /// <param name="name">The name of the machine.</param>
    /// <param name="snapshotId">The full ID of the snapshot, or <see langword="null"/> for the latest.</param>
    /// <param name="cancellationToken">Cancels the proof.</param>
    /// <returns>A finding for the snapshot, and one for each declared file when it was restored.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> is <see langword="null"/>.</exception>
    public async Task<IReadOnlyList<BackupFinding>> ProveMachine(string name, string? snapshotId, CancellationToken cancellationToken) =>
        await ProveMachine(name, snapshotId, new RestoreOutput(), cancellationToken).ConfigureAwait(false);

    /// <summary>Restores the declared files of a machine of the fleet and compares them.</summary>
    /// <param name="name">The name of the machine.</param>
    /// <param name="snapshotId">The full ID of the snapshot, or <see langword="null"/> for the latest.</param>
    /// <param name="restoreOutput">Where the restored files go, and whether they are kept.</param>
    /// <param name="cancellationToken">Cancels the proof.</param>
    /// <returns>A finding for the snapshot, and one for each declared file when it was restored.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> or <paramref name="restoreOutput"/> is <see langword="null"/>.</exception>
    public async Task<IReadOnlyList<BackupFinding>> ProveMachine(
        string name, string? snapshotId, RestoreOutput restoreOutput, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(restoreOutput);
        return _configuration.Fleet is { } fleet && fleet.Proofs?.FirstOrDefault(proofs => proofs.Machine == name) is { } declared
            ? await WithRestic(
                name,
                async restic =>
                {
                    var inventory = await FleetInventory.Read(_root, fleet, _host, cancellationToken).ConfigureAwait(false);
                    var machine = inventory.Machines.FirstOrDefault(machine => machine.Name == name) ?? throw new InvalidOperationException("The inventory has no such machine.");
                    if (machine.Repository is null)
                    {
                        return [new BackupFinding(name, BackupVerdict.Failed, DormantMessage)];
                    }

                    var target = await _targets.Find(machine, inventory, fleet, SnapshotPath.Archive(declared.Root), cancellationToken).ConfigureAwait(false);
                    return await _snapshots.Prove(restic, target, declared.Proofs, snapshotId, restoreOutput, cancellationToken).ConfigureAwait(false);
                },
                cancellationToken).ConfigureAwait(false)
            : [Refused(name, $"{BackupsConfiguration.RelativePath} declares no proofs for this machine.")];
    }

    private static BackupFinding Refused(string name, string message) => new(name, BackupVerdict.Refused, message);

    /// <summary>Runs a check and turns an expected failure into a finding, so that one machine does not hide the others.</summary>
    private static async Task<IReadOnlyList<BackupFinding>> Guard(string name, Func<Task<IReadOnlyList<BackupFinding>>> check)
    {
        try
        {
            return await check().ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is InvalidOperationException or IOException or UnauthorizedAccessException)
        {
            return [Refused(name, exception.Message)];
        }
        catch (Exception exception) when (exception is Win32Exception or TimeoutException)
        {
            return [Refused(name, "A program did not start or did not end in time.")];
        }
    }

    private async Task<IReadOnlyList<BackupFinding>> WithRestic(
        string name, Func<PinnedRestic, Task<IReadOnlyList<BackupFinding>>> check, CancellationToken cancellationToken) =>
        await Guard(
            name,
            async () =>
            {
                var declaration = _configuration.Restic ?? throw new InvalidOperationException($"{BackupsConfiguration.RelativePath} has no restic section, which this check needs.");
                using var restic = await PinnedRestic.Open(declaration, _host, cancellationToken).ConfigureAwait(false);
                return await check(restic).ConfigureAwait(false);
            }).ConfigureAwait(false);

    private FleetDeclaration Fleet() =>
        _configuration.Fleet ?? throw new InvalidOperationException($"{BackupsConfiguration.RelativePath} has no fleet section, which this check needs.");
}
