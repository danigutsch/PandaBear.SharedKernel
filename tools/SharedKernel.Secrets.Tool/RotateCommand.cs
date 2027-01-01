using System.CommandLine;
using SharedKernel.CommandLine;
using SharedKernel.Processes;

namespace SharedKernel.Secrets.Tool;

/// <summary>Builds the <c>rotate</c> command.</summary>
internal static class RotateCommand
{
    /// <summary>Creates the command.</summary>
    /// <param name="rootOption">The option that names the repository.</param>
    /// <param name="identityOption">The option that names the age identity file.</param>
    /// <param name="forceOption">The option that makes the change.</param>
    /// <param name="environment">What the command needs from the outside world.</param>
    public static Command Create(RootOption rootOption, FileOption identityOption, Option<bool> forceOption, SecretsCommandLine environment)
    {
        var rotateFile = new Argument<string>("file") { Description = "The encrypted YAML or JSON file, relative to the root." };
        var rotate = new Command("rotate", "Encrypt a file again with a new data key for exactly the recipients of its creation rule (sops rotate), so a removed recipient's copy of the old key reads nothing new. Previews unless --force is given.")
        {
            rotateFile,
            rootOption,
            identityOption,
            forceOption,
        };
        CommandExecution.SetRootAction(rotate, rootOption, environment, async (parseResult, repository, ct) =>
        {
            var force = parseResult.GetValue(forceOption);
            var identity = force ? await CommandExecution.Identity(parseResult, identityOption, environment, ct).ConfigureAwait(false) : CommandExecution.OptionalIdentity(parseResult, identityOption, environment);
            return force && identity is null
                ? ToolExitCodes.NoResult
                : await repository.Rotate(
                    new RotateSettings { File = parseResult.GetValue(rotateFile)!, IdentityPath = identity, Force = force },
                    parseResult.InvocationConfiguration.Output,
                    parseResult.InvocationConfiguration.Error,
                    ct).ConfigureAwait(false);
        });

        return rotate;
    }
}
