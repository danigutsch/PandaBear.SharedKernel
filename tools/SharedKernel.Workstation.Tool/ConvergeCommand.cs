using System.CommandLine;
using SharedKernel.Convergence;
using SharedKernel.IO;
using SharedKernel.Packages;
using SharedKernel.Processes;

namespace SharedKernel.Workstation.Tool;

/// <summary>The <c>workstation converge</c> command.</summary>
internal static class ConvergeCommand
{
    private const string Name = "converge";

    /// <summary>Creates the command.</summary>
    /// <param name="workingDirectory">The absolute directory that the root is resolved from.</param>
    /// <param name="host">The host.</param>
    public static Command Create(string workingDirectory, ToolHost host)
    {
        var allowElevation = SudoStepCommand.AllowElevation();
        var distribution = HyperVFirewallCommand.Distribution(isRequired: false);
        DirectoryOption assets = new(
            "--assets", "Directory that the sources of homeFiles are below. Defaults to the repository root.", workingDirectory);
        DirectoryOption secretsRoot = new(
            "--secrets-root", "Root directory of the encrypted files and of .config/sharedkernel-secrets.json. Defaults to the repository root.", workingDirectory);
        Option<string> device = new("--device") { Description = "Name of this device, for authorizedKeys. The document must be for the same one.", HelpName = "name" };
        Option<string> identity = new("--identity") { Description = "Absolute path of the age identity file that decrypts the documents.", HelpName = "file" };
        var command = StepCommand.CreateModes(
            new Command(Name, "Run every declared section, and the declared packages, in one fixed order. apply then checks all of them again."),
            workingDirectory,
            [allowElevation, distribution, assets, secretsRoot, device],
            async (request, cancellationToken) =>
            {
                var elevate = request.ParseResult.GetValue(allowElevation);

                // WHY: A link that changes during the run must not lead a later read to another directory than the one that was checked.
                var root = FilePaths.ResolveLinks(request.Root);
                var documentRoot = request.ParseResult.GetValue(secretsRoot) is { } other ? FilePaths.ResolveLinks(other) : root;
                DocumentReader documents = new(
                    documentRoot, request.Apply ? request.ParseResult.GetValue(identity) : null, host.FindSops);
                using var client = PackageHttp.CreateDownloadClient();

                // WHY: The run reads the configuration itself and checks on every system who can change it.
                WorkstationConverge converge = new(root, host.Workstation)
                {
                    AllowElevation = elevate,
                    Assets = request.ParseResult.GetValue(assets),
                    Distribution = request.ParseResult.GetValue(distribution),
                    Device = request.ParseResult.GetValue(device),
                    ReadDocuments = documents.Read,
                    PackageSteps = await PackageSteps.Read(root, host, client, elevate, cancellationToken).ConfigureAwait(false),
                };
                return await Write(await converge.Run(request.Apply, cancellationToken).ConfigureAwait(false), request).ConfigureAwait(false);
            });

        // WHY: A plan never decrypts, so it takes no identity.
        command.Subcommands.Single(static mode => mode.Name == "apply").Options.Add(identity);
        return command;
    }

    /// <summary>Prints the report and returns the highest exit code that a part of it reached.</summary>
    private static async Task<int> Write(WorkstationConvergeReport report, ModeRequest request)
    {
        foreach (var step in report.Run.Steps)
        {
            await StepCommand.Write(step, request).ConfigureAwait(false);
        }

        foreach (var note in report.Notes)
        {
            await WorkstationCommandLine.WriteLines(request.Error, note).ConfigureAwait(false);
        }

        var undone = await WriteUndone(report.Verification, request).ConfigureAwait(false);
        foreach (var step in report.Run.Steps)
        {
            await WorkstationCommandLine.WriteLines(
                request.Output, $"{Name}: {step.Name}: {Outcome(step, undone, report.NotCompared)}").ConfigureAwait(false);
        }

        if (report.Run.Steps.Count == 0)
        {
            await WorkstationCommandLine.WriteLines(request.Output, $"{Name}: no section to run").ConfigureAwait(false);
        }

        if (report.CredentialFailure is { } failure)
        {
            await WorkstationCommandLine.WriteLines(request.Error, failure).ConfigureAwait(false);
            return ToolExitCodes.NoResult;
        }

        return report.Verification is { } verification
            ? Math.Max(StepCommand.ExitCode(report.Run), StepCommand.ExitCode(verification))
            : StepCommand.ExitCode(report.Run);
    }

    /// <summary>Prints what the check after an apply found, and returns the names of those sections.</summary>
    private static async Task<string[]> WriteUndone(ConvergenceReport? verification, ModeRequest request)
    {
        StepReport[] undone = [.. (verification?.Steps ?? []).Where(static step => step.Observed.Kind != ObservationKind.Satisfied)];
        foreach (var step in undone)
        {
            await StepCommand.WriteRemaining(step.Name, step.Observed, request).ConfigureAwait(false);
            if (step.Observed.Reason is { } reason)
            {
                await WorkstationCommandLine.WriteLines(request.Error, $"{step.Name}: {reason}").ConfigureAwait(false);
            }
        }

        string[] names = [.. undone.Select(static step => step.Name)];
        if (names.Length > 0)
        {
            await WorkstationCommandLine.WriteLines(
                request.Error, $"{Name}: the check after the apply found differences in {string.Join(", ", names)}").ConfigureAwait(false);
        }

        return names;
    }

    private static string Outcome(StepReport step, string[] undone, IReadOnlyList<string> notCompared) => step switch
    {
        _ when undone.Contains(step.Name) => "changed again",
        _ when notCompared.Contains(step.Name) => "not compared, needs the document",
        { Observed.Kind: ObservationKind.Satisfied } => "matches",
        { Observed.Kind: ObservationKind.Blocked } or { Remaining.Kind: ObservationKind.Blocked } => "blocked",
        { Executions.Count: 0 } => "differs",
        { Remaining.Kind: ObservationKind.Satisfied } => "applied",
        _ => StepCommand.IsRefused(step) ? "refused" : "failed",
    };
}
