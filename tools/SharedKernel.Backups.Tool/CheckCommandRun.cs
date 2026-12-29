using System.CommandLine;
using System.Runtime.Versioning;
using SharedKernel.Backups.Restic;
using SharedKernel.CommandLine;

namespace SharedKernel.Backups.Tool;

/// <summary>Runs the checks of <c>status</c> and <c>restore-proof</c>.</summary>
internal static class CheckCommandRun
{
    /// <summary>Runs a check of the pinned restic and reports its findings.</summary>
    /// <param name="parseResult">The parsed command line.</param>
    /// <param name="root">The option with the repository root.</param>
    /// <param name="host">The host.</param>
    /// <param name="request">The check.</param>
    /// <param name="cancellationToken">Cancels the check.</param>
    public static async Task<int> Run(
        ParseResult parseResult, RootOption root, BackupsHost host, CheckRequest request, CancellationToken cancellationToken) =>
        await BackupsCommandLine.Execute(
            parseResult,
            async output =>
            {
                if (!OperatingSystem.IsLinux())
                {
                    throw new InvalidOperationException("This command needs Linux.");
                }

                var directory = root.GetExistingDirectory(parseResult);
                var configuration = await BackupsConfiguration.Read(directory, cancellationToken).ConfigureAwait(false);
                var findings = await Findings(new BackupVerifier(directory, configuration, host.Checks, request.Options), request, output, cancellationToken).ConfigureAwait(false);
                return await BackupsCommandLine.Report(output, findings).ConfigureAwait(false);
            }).ConfigureAwait(false);

    [SupportedOSPlatform("linux")]
    private static async Task<IReadOnlyList<BackupFinding>> Findings(BackupVerifier verifier, CheckRequest request, TextWriter output, CancellationToken cancellationToken) => request switch
    {
        { Name: null, IsFleet: true } => await verifier.CheckFleet(cancellationToken).ConfigureAwait(false),
        { Name: null } => await verifier.CheckSources(cancellationToken).ConfigureAwait(false),
        { IsFleet: true } => await verifier.ProveMachine(request.Name, request.Snapshot, Output(request, output), cancellationToken).ConfigureAwait(false),
        _ => await verifier.ProveSource(request.Name, request.Snapshot, Output(request, output), cancellationToken).ConfigureAwait(false),
    };

    private static RestoreOutput Output(CheckRequest request, TextWriter output) => new()
    {
        Target = request.Target,
        KeepsTemporaryFiles = request.KeepsFiles,
        OnKept = async directory => await BackupsCommandLine.WriteLines(
            output, $"{"kept",-7}  {directory}  The directory holds restored files, also secrets. Delete it when you are done.").ConfigureAwait(false),
    };
}
