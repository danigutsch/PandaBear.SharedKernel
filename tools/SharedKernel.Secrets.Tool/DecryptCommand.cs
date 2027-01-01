using System.CommandLine;
using SharedKernel.CommandLine;
using SharedKernel.Processes;

namespace SharedKernel.Secrets.Tool;

/// <summary>Builds the <c>decrypt</c> command.</summary>
internal static class DecryptCommand
{
    /// <summary>Creates the command.</summary>
    /// <param name="rootOption">The option that names the repository.</param>
    /// <param name="identityOption">The option that names the age identity file.</param>
    /// <param name="forceOption">The option that makes the change.</param>
    /// <param name="environment">What the command needs from the outside world.</param>
    public static Command Create(RootOption rootOption, FileOption identityOption, Option<bool> forceOption, SecretsCommandLine environment)
    {
        var decryptTarget = new Argument<string>("target") { Description = "An encrypted file, or file#key.path for one value, relative to the root." };
        var decryptOutput = new FileOption("--output", workingDirectory: null)
        {
            Aliases = { "-o" },
            Description = "Write the plaintext to environment new file inside the root (mode 0600, written through a temporary file) instead of standard output. Relative to the root, no symbolic links. Needs --force.",
        };
        var decrypt = new Command("decrypt", "Decrypt a file or one value to standard output. Writes to a file only with --output and --force.")
        {
            decryptTarget,
            rootOption,
            identityOption,
            decryptOutput,
            forceOption,
        };
        CommandExecution.SetRootAction(decrypt, rootOption, environment, async (parseResult, repository, ct) =>
        {
            var identity = await CommandExecution.Identity(parseResult, identityOption, environment, ct).ConfigureAwait(false);
            return identity is null
                ? ToolExitCodes.NoResult
                : await repository.Decrypt(
                    new DecryptSettings
                    {
                        Target = parseResult.GetValue(decryptTarget)!,
                        IdentityPath = identity,
                        OutputPath = parseResult.GetValue(decryptOutput),
                        Force = parseResult.GetValue(forceOption),
                        OpenPlaintextOutput = environment.OpenStandardOutput,
                    },
                    parseResult.InvocationConfiguration.Error,
                    ct).ConfigureAwait(false);
        });

        return decrypt;
    }
}
