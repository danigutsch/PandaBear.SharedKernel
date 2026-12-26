using System.CommandLine;
using SharedKernel.CommandLine;
using SharedKernel.Processes;

namespace SharedKernel.Workstation.Tool;

/// <summary>The <c>workstation private-files</c> commands.</summary>
internal static class PrivateFilesCommand
{
    private const string RevisionDescription =
        "What names this version of the document, such as the digest of the encrypted file. It is recorded and not protected.";

    /// <summary>Creates the command.</summary>
    /// <param name="workingDirectory">The absolute directory that the root is resolved from.</param>
    /// <param name="host">The host.</param>
    public static Command Create(string workingDirectory, WorkstationHost host)
    {
        Option<string> revision = new("--revision") { Description = RevisionDescription + " Without it, nothing is recorded." };
        var command = StepCommand.Create(
            new Command("private-files", "Put declared values of the decrypted JSON document on standard input into files that only their owner can read."),
            workingDirectory,
            [revision],
            async (request, cancellationToken) =>
            {
                var declaration = Declaration(request.Configuration);
                using var document = await ProtectedInput.Read(host, PrivateDocument.Parse, cancellationToken).ConfigureAwait(false);
                PrivateFilesStep step;
                try
                {
                    step = new PrivateFilesStep(declaration, document, WorkstationCommandLine.Home(host), request.ParseResult.GetValue(revision));
                }
                catch (ArgumentException exception)
                {
                    throw new InvalidOperationException(exception.Message, exception);
                }

                return await StepCommand.Run(step, request, mayElevate: false, cancellationToken).ConfigureAwait(false);
            },
            ReadConfiguration);
        command.Subcommands.Add(CreateStatus(workingDirectory, host));
        return command;
    }

    private static async Task<WorkstationConfiguration> ReadConfiguration(string directory, CancellationToken cancellationToken)
    {
        // WHY: The configuration decides which file gets a secret, and only these systems can check who can change it.
        if (!OperatingSystem.IsLinux() && !OperatingSystem.IsWindows())
        {
            throw new PlatformNotSupportedException("The private-files commands need Linux or Windows.");
        }

        return await TrustedConfiguration.Read(directory, cancellationToken).ConfigureAwait(false);
    }

    private static PrivateFilesDeclaration Declaration(WorkstationConfiguration configuration) =>
        WorkstationCommandLine.Required(configuration.PrivateFiles, "privateFiles");

    private static Command CreateStatus(string workingDirectory, WorkstationHost host)
    {
        RootOption root = new(workingDirectory);
        Option<string> revision = new("--revision") { Description = RevisionDescription, Required = true };
        Command command = new("status", "Report without the document whether the last delivery was of this revision and is unchanged. Does not check access control lists on Windows. Changes nothing.") { root, revision };
        command.SetAction(async (parseResult, cancellationToken) => await WorkstationCommandLine.Execute(parseResult, async (output, error) =>
        {
            var declaration = Declaration(await ReadConfiguration(root.GetExistingDirectory(parseResult), cancellationToken).ConfigureAwait(false));
            bool isDelivered;
            try
            {
                isDelivered = await PrivateFilesStep.IsDelivered(
                    declaration, WorkstationCommandLine.Home(host), parseResult.GetRequiredValue(revision), cancellationToken).ConfigureAwait(false);
            }
            catch (ArgumentException exception)
            {
                throw new InvalidOperationException(exception.Message, exception);
            }

            await WorkstationCommandLine.WriteLines(output, isDelivered ? "private-files: delivered" : "private-files: not delivered").ConfigureAwait(false);
            if (isDelivered && host.IsWindows)
            {
                await WorkstationCommandLine.WriteLines(error, "private-files: note: the access control lists of the files were not checked. plan checks them.").ConfigureAwait(false);
            }

            return isDelivered ? ToolExitCodes.Success : ToolExitCodes.Failed;
        }).ConfigureAwait(false));
        return command;
    }
}
