using System.CommandLine;
using System.Runtime.Versioning;
using SharedKernel.Backups.Restic;
using SharedKernel.CommandLine;

namespace SharedKernel.Backups.Tool;

/// <summary>Runs the checks of <c>status</c> and <c>restore-proof</c>.</summary>
/// <param name="root">The option with the repository root.</param>
/// <param name="host">The host.</param>
/// <param name="options">The options that say what the check reports, and where it looks for credentials.</param>
internal sealed class CheckCommandRun(RootOption root, BackupsCommandLine host, CheckOptions options)
{
    /// <summary>Checks the ages of the latest snapshots, or restores and compares the files of one, and reports the findings.</summary>
    /// <param name="parseResult">The parsed command line.</param>
    /// <param name="isFleet">Whether the check is about the fleet and not about the sources of this machine.</param>
    /// <param name="ct">Cancels the check.</param>
    /// <param name="name">The source or the machine whose files are restored, or <see langword="null"/> to check only ages.</param>
    /// <param name="snapshot">The full ID of the snapshot to restore, or <see langword="null"/> for the latest.</param>
    /// <param name="restored">Where the restored files go and whether they stay.</param>
    public async Task<int> Run(ParseResult parseResult, bool isFleet, CancellationToken ct, string? name = null, string? snapshot = null, RestoreOutput? restored = null) =>
        await CommandExecution.Execute(
            parseResult,
            async output =>
            {
                if (!OperatingSystem.IsLinux())
                {
                    throw new InvalidOperationException("This command needs Linux.");
                }

                var directory = root.GetExistingDirectory(parseResult);
                var configuration = await BackupsConfiguration.Read(directory, ct).ConfigureAwait(false);
                BackupVerifier verifier = new(directory, configuration, host.Checks, options.Read(parseResult));
                var findings = name is null
                    ? await CheckAges(verifier, isFleet, ct).ConfigureAwait(false)
                    : await Prove(verifier, isFleet, name, snapshot, restored ?? new RestoreOutput(), ct).ConfigureAwait(false);
                return await CommandExecution.Report(output, findings).ConfigureAwait(false);
            }).ConfigureAwait(false);

    [SupportedOSPlatform("linux")]
    private static async Task<IReadOnlyList<BackupFinding>> CheckAges(BackupVerifier verifier, bool isFleet, CancellationToken ct) => isFleet
        ? await verifier.CheckFleet(ct).ConfigureAwait(false)
        : await verifier.CheckSources(ct).ConfigureAwait(false);

    [SupportedOSPlatform("linux")]
    private static async Task<IReadOnlyList<BackupFinding>> Prove(BackupVerifier verifier, bool isFleet, string name, string? snapshot, RestoreOutput restored, CancellationToken ct) => isFleet
        ? await verifier.ProveMachine(name, snapshot, restored, ct).ConfigureAwait(false)
        : await verifier.ProveSource(name, snapshot, restored, ct).ConfigureAwait(false);
}
