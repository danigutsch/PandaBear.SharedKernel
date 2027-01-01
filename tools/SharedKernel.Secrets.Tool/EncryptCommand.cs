using System.CommandLine;
using SharedKernel.CommandLine;

namespace SharedKernel.Secrets.Tool;

/// <summary>Builds the <c>encrypt</c> command.</summary>
internal static class EncryptCommand
{
    /// <summary>Creates the command.</summary>
    /// <param name="rootOption">The option that names the repository.</param>
    /// <param name="forceOption">The option that makes the change.</param>
    /// <param name="environment">What the command needs from the outside world.</param>
    public static Command Create(RootOption rootOption, Option<bool> forceOption, SecretsCommandLine environment)
    {
        var encryptFile = new Argument<string>("file") { Description = "The new encrypted file, relative to the root, such as secrets/app.sops.yaml. A creation rule must match it." };
        var encrypt = new Command("encrypt", "Encrypt standard input to the recipients of the matching creation rule and create the file. Previews unless --force is given; never overwrites.")
        {
            encryptFile,
            rootOption,
            forceOption,
        };
        CommandExecution.SetRootAction(encrypt, rootOption, environment, async (parseResult, repository, ct) => await repository.Encrypt(
            new EncryptSettings
            {
                File = parseResult.GetValue(encryptFile)!,
                Force = parseResult.GetValue(forceOption),
                OpenPlaintext = environment.OpenStandardInput,
            },
            parseResult.InvocationConfiguration.Output,
            parseResult.InvocationConfiguration.Error,
            ct).ConfigureAwait(false));

        return encrypt;
    }
}
