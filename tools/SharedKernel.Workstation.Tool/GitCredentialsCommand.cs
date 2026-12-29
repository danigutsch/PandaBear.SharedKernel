using System.CommandLine;
using SharedKernel.CommandLine;
using SharedKernel.Processes;

namespace SharedKernel.Workstation.Tool;

/// <summary>The <c>workstation git-credentials</c> commands.</summary>
internal static class GitCredentialsCommand
{
    private const string RevisionDescription =
        "What names this version of the document, such as the digest of the encrypted file. It is recorded and not protected.";

    /// <summary>Creates the command.</summary>
    /// <param name="workingDirectory">The absolute directory that the root is resolved from.</param>
    /// <param name="host">The host.</param>
    public static Command Create(string workingDirectory, ToolHost host)
    {
        Option<string> revision = new("--revision") { Description = RevisionDescription + " Without it, nothing is recorded." };
        var command = StepCommand.Create(
            new Command("git-credentials", "Give declared values of the decrypted JSON document on standard input to Git as credentials, which its credential helper keeps."),
            workingDirectory,
            [revision],
            async (request, cancellationToken) =>
            {
                WorkstationCommandLine.RequirePlatform(host.Workstation.IsLinux, "Linux");
                var declaration = WorkstationCommandLine.Required(request.Configuration.GitCredentials, "gitCredentials");
                using var document = await ProtectedInput.Read(host.OpenInput, host.InputLimit, PrivateDocument.Parse, cancellationToken).ConfigureAwait(false);
                GitCredentialsStep step;
                try
                {
                    step = new GitCredentialsStep(declaration, document, host.Workstation.RequireHome(), request.ParseResult.GetValue(revision));
                }
                catch (ArgumentException exception)
                {
                    throw new InvalidOperationException(exception.Message, exception);
                }

                return await StepCommand.Run(step, request, mayElevate: false, cancellationToken).ConfigureAwait(false);
            });
        command.Subcommands.Add(CreateStatus(workingDirectory, host.Workstation));
        return command;
    }

    private static Command CreateStatus(string workingDirectory, WorkstationHost host)
    {
        RootOption root = new(workingDirectory);
        Option<string> revision = new("--revision") { Description = RevisionDescription, Required = true };
        Command command = new("status", "Report without the document whether the last delivery was of this revision and Git still has its credentials. Changes nothing.") { root, revision };
        command.SetAction(async (parseResult, cancellationToken) => await WorkstationCommandLine.Execute(parseResult, async (output, _) =>
        {
            var configuration = await WorkstationCommandLine.Configuration(root.GetExistingDirectory(parseResult), skipsAccessCheck: false, cancellationToken).ConfigureAwait(false);
            WorkstationCommandLine.RequirePlatform(host.IsLinux, "Linux");
            var declaration = WorkstationCommandLine.Required(configuration.GitCredentials, "gitCredentials");
            bool isDelivered;
            try
            {
                isDelivered = await GitCredentialsStep.IsDelivered(declaration, host.RequireHome(), parseResult.GetRequiredValue(revision), cancellationToken).ConfigureAwait(false);
            }
            catch (Exception exception) when (exception is ArgumentException or TimeoutException)
            {
                throw new InvalidOperationException(exception.Message, exception);
            }

            await WorkstationCommandLine.WriteLines(output, isDelivered ? "git-credentials: delivered" : "git-credentials: not delivered").ConfigureAwait(false);
            return isDelivered ? ToolExitCodes.Success : ToolExitCodes.Failed;
        }).ConfigureAwait(false));
        return command;
    }
}
