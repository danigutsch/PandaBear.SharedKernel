using System.CommandLine;
using SharedKernel.CommandLine;
using SharedKernel.Processes;

namespace SharedKernel.Secrets.Tool;

/// <summary>Builds the commands that list, check and update the recipients of an encrypted file.</summary>
internal static class RecipientsCommands
{
    /// <summary>Creates the <c>recipients</c> command group.</summary>
    public static Command Create(RootOption rootOption, FileOption identityOption, Option<bool> forceOption, SecretsEnvironment environment) =>
        new("recipients", "Inspect, check, and update the recipients of encrypted files.")
        {
            List(rootOption, environment),
            Check(rootOption, environment),
            Update(rootOption, identityOption, forceOption, environment),
        };

    private static Command List(RootOption rootOption, SecretsEnvironment environment)
    {
        var listFile = new Argument<string>("file") { Description = "The encrypted YAML or JSON file, relative to the root." };
        var list = new Command("list", "Print the recipients that a file is encrypted to. Reads the file's metadata; decrypts nothing.")
        {
            listFile,
            rootOption,
        };
        SecretsCommandLine.SetRootAction(list, rootOption, environment, async (parseResult, repository, cancellationToken) => await repository.ListRecipients(
            parseResult.GetValue(listFile)!,
            parseResult.InvocationConfiguration.Output,
            parseResult.InvocationConfiguration.Error,
            cancellationToken).ConfigureAwait(false));
        return list;
    }

    private static Command Check(RootOption rootOption, SecretsEnvironment environment)
    {
        var checkFile = new Argument<string>("file") { Description = "The encrypted YAML or JSON file, relative to the root." };
        var proveWith = new FilesOption("--prove-with-identity", environment.WorkingDirectory)
        {
            Description = "An identity file that must be able to decrypt the file. A trial decryption, run by sops in an empty directory with no configuration; the plaintext is discarded. Repeatable.",
        };
        var proveAbsent = new FilesOption("--prove-absent-identity", environment.WorkingDirectory)
        {
            Description = "An identity file that must NOT be able to decrypt the file, such as a revoked key. Only meaningful next to a --prove-with-identity that decrypts. Repeatable.",
        };
        var check = new Command("check", "Check that a file's labels are consistent with the recipients of its creation rule. Labels are not proof of who can decrypt; add --prove-with-identity for that.")
        {
            checkFile,
            rootOption,
            proveWith,
            proveAbsent,
        };
        SecretsCommandLine.SetRootAction(check, rootOption, environment, async (parseResult, repository, cancellationToken) => await repository.CheckRecipients(
            new CheckRecipientsSettings
            {
                File = parseResult.GetValue(checkFile)!,
                ProveWithIdentities = parseResult.GetValue(proveWith) ?? [],
                ProveAbsentIdentities = parseResult.GetValue(proveAbsent) ?? [],
            },
            parseResult.InvocationConfiguration.Output,
            parseResult.InvocationConfiguration.Error,
            cancellationToken).ConfigureAwait(false));
        return check;
    }

    private static Command Update(RootOption rootOption, FileOption identityOption, Option<bool> forceOption, SecretsEnvironment environment)
    {
        var updateFile = new Argument<string>("file") { Description = "The encrypted YAML or JSON file, relative to the root." };
        var update = new Command("update", "Make a file's recipients exactly those of its creation rule, keeping the data key (sops updatekeys). Change who can read a file by changing its rule, then run this. Previews unless --force is given.")
        {
            updateFile,
            rootOption,
            identityOption,
            forceOption,
        };
        SecretsCommandLine.SetRootAction(update, rootOption, environment, async (parseResult, repository, cancellationToken) =>
        {
            var force = parseResult.GetValue(forceOption);
            var identity = force ? await SecretsCommandLine.Identity(parseResult, identityOption, environment, cancellationToken).ConfigureAwait(false) : SecretsCommandLine.OptionalIdentity(parseResult, identityOption, environment);
            return force && identity is null
                ? ToolExitCodes.NoResult
                : await repository.UpdateRecipients(
                    new UpdateRecipientsSettings { File = parseResult.GetValue(updateFile)!, IdentityPath = identity, Force = force },
                    parseResult.InvocationConfiguration.Output,
                    parseResult.InvocationConfiguration.Error,
                    cancellationToken).ConfigureAwait(false);
        });
        return update;
    }
}
