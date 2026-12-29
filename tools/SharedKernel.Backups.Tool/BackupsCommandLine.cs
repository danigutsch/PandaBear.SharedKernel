using System.CommandLine;
using System.Runtime.Versioning;
using SharedKernel.Backups.Restic;
using SharedKernel.CommandLine;
using SharedKernel.InputNormalization;
using SharedKernel.Processes;

namespace SharedKernel.Backups.Tool;

/// <summary>Builds the <c>backups</c> command tree.</summary>
internal static class BackupsCommandLine
{
    /// <summary>Creates the root command.</summary>
    /// <param name="workingDirectory">The absolute directory that a relative <c>--root</c> and the default root are resolved from.</param>
    /// <param name="host">The host.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    public static RootCommand Create(string workingDirectory, BackupsHost host)
    {
        ArgumentNullException.ThrowIfNull(workingDirectory);
        ArgumentNullException.ThrowIfNull(host);
        RootCommand root = new("Checks the restic backups that .config/sharedkernel-backups.json declares. Only task apply and credentials apply change this machine.");

        // WHY: Consumer caller tests parse command lines with [diagram] without running them.
        root.Directives.Add(new DiagramDirective());
        root.Subcommands.Add(StatusCommand.Create(workingDirectory, host));
        root.Subcommands.Add(RestoreProofCommand.Create(workingDirectory, host));
        root.Subcommands.Add(CatalogCommand.Create(workingDirectory, host));
        root.Subcommands.Add(TaskCommand.Create(workingDirectory, host));
        root.Subcommands.Add(CredentialsCommand.Create(workingDirectory, host));
        return root;
    }

    /// <summary>Runs a command and prints the message of a refusal or a host failure instead of failing.</summary>
    /// <param name="parseResult">The parsed command line.</param>
    /// <param name="action">The command, which gets the writer of its output.</param>
    public static async Task<int> Execute(ParseResult parseResult, Func<TextWriter, Task<int>> action)
    {
        try
        {
            return await action(parseResult.InvocationConfiguration.Output).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            await WriteLines(parseResult.InvocationConfiguration.Error, "The command was canceled.").ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is InvalidOperationException or IOException or UnauthorizedAccessException or NotSupportedException or ArgumentException)
        {
            await WriteLines(parseResult.InvocationConfiguration.Error, exception.Message).ConfigureAwait(false);
        }

        return ToolExitCodes.NoResult;
    }

    /// <summary>Runs a check of the pinned restic and reports its findings.</summary>
    /// <param name="parseResult">The parsed command line.</param>
    /// <param name="root">The option with the repository root.</param>
    /// <param name="host">The host.</param>
    /// <param name="request">The check.</param>
    /// <param name="cancellationToken">Cancels the check.</param>
    public static async Task<int> Check(
        ParseResult parseResult, RootOption root, BackupsHost host, CheckRequest request, CancellationToken cancellationToken) =>
        await Execute(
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
                return await Report(output, findings).ConfigureAwait(false);
            }).ConfigureAwait(false);

    /// <summary>Writes a line for each finding and each of its details, and returns the exit code of the worst one.</summary>
    public static async Task<int> Report(TextWriter output, IReadOnlyList<BackupFinding> findings)
    {
        foreach (var finding in findings)
        {
            await WriteLines(output, $"{Label(finding.Verdict),-7}  {finding.Name}  {finding.Message}").ConfigureAwait(false);
            foreach (var detail in finding.Details ?? [])
            {
                // WHY: A detail can hold text from the server. Its line breaks are escaped too, so it cannot look like another finding.
                await WriteLines(output, $"{"detail",-7}  {finding.Name}  {ControlCharacters.Escape(detail)}").ConfigureAwait(false);
            }
        }

        return ExitCode(findings);
    }

    /// <summary>Writes a message with its control characters escaped, also after a cancellation.</summary>
    public static async Task WriteLines(TextWriter writer, string message)
    {
        foreach (var line in ControlCharacters.EscapeLines(message))
        {
            // WHY: The reason of a canceled run must still appear, and its canceled token would drop it.
            await writer.WriteLineAsync(line.AsMemory(), CancellationToken.None).ConfigureAwait(false);
        }
    }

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
        OnKept = async directory => await WriteLines(
            output, $"{"kept",-7}  {directory}  The directory holds restored files, also secrets. Delete it when you are done.").ConfigureAwait(false),
    };

    private static string Label(BackupVerdict verdict) => verdict switch
    {
        BackupVerdict.Passed => "passed",
        BackupVerdict.Dormant => "dormant",
        BackupVerdict.Pending => "pending",
        BackupVerdict.Failed => "failed",
        _ => "refused",
    };

    /// <summary>Returns the exit code of the worst finding.</summary>
    private static int ExitCode(IReadOnlyList<BackupFinding> findings) => findings.Max(static finding => finding.Verdict) switch
    {
        BackupVerdict.Passed or BackupVerdict.Dormant => ToolExitCodes.Success,
        BackupVerdict.Pending or BackupVerdict.Failed => ToolExitCodes.Failed,
        _ => ToolExitCodes.NoResult,
    };
}
