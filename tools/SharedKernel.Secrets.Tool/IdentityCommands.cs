using System.CommandLine;
using SharedKernel.Processes;
using SharedKernel.Secrets.Age;

namespace SharedKernel.Secrets.Tool;

/// <summary>Builds the commands that check and restore the age identity file of this machine.</summary>
internal static class IdentityCommands
{
    /// <summary>Creates the <c>identity</c> command group.</summary>
    public static Command Create(FileOption identityOption, Option<bool> forceOption, SecretsEnvironment environment) =>
        new("identity", "Check or restore the age identity file. Never prints key material.")
        {
            Check(identityOption, environment),
            Restore(identityOption, forceOption, environment),
        };

    private static AgeIdentityFiles Files(SecretsEnvironment environment) =>
        new(() => ProcessAgeTool.Find(environment.Runner, environment.ExecutableResolver));

    private static Command Check(FileOption identityOption, SecretsEnvironment environment)
    {
        var recipients = new Option<string[]>("--recipient")
        {
            Description = "A public age recipient whose identity the file must hold. Repeatable. Without it and --single the content is not read.",
            HelpName = "age1...",
            AllowMultipleArgumentsPerToken = false,
        };
        var single = new Option<bool>("--single")
        {
            Description = "Require that the file holds exactly one identity. The same identity twice counts as one.",
        };
        var check = new Command("check", "Check that the identity file exists as a regular file that only you can use, in a directory that only you can use, with no symbolic link in its path.")
        {
            identityOption,
            recipients,
            single,
        };
        check.SetAction(async (parseResult, cancellationToken) =>
        {
            var identity = await SecretsCommandLine.Identity(parseResult, identityOption, environment, cancellationToken).ConfigureAwait(false);
            return identity is null
                ? ToolExitCodes.NoResult
                : await Files(environment).Check(
                    new CheckIdentitySettings
                    {
                        IdentityPath = identity,
                        Recipients = parseResult.GetValue(recipients) ?? [],
                        RequireSingle = parseResult.GetValue(single),
                    },
                    parseResult.InvocationConfiguration.Output,
                    parseResult.InvocationConfiguration.Error,
                    cancellationToken).ConfigureAwait(false);
        });
        return check;
    }

    private static Command Restore(FileOption identityOption, Option<bool> forceOption, SecretsEnvironment environment)
    {
        var recipient = new Option<string>("--recipient")
        {
            Description = "The public age recipient that the identity must belong to. Another identity is not written.",
            HelpName = "age1...",
        };
        var restore = new Command("restore", "Read one age identity from standard input and write it to a new file with mode 0600. Previews unless --force is given; never overwrites.")
        {
            identityOption,
            recipient,
            forceOption,
        };
        restore.SetAction(async (parseResult, cancellationToken) =>
        {
            var identity = await SecretsCommandLine.Identity(parseResult, identityOption, environment, cancellationToken).ConfigureAwait(false);
            return identity is null
                ? ToolExitCodes.NoResult
                : await Files(environment).Restore(
                    new RestoreIdentitySettings
                    {
                        IdentityPath = identity,
                        Recipient = parseResult.GetValue(recipient),
                        Force = parseResult.GetValue(forceOption),
                        OpenIdentity = environment.OpenStandardInput,
                    },
                    parseResult.InvocationConfiguration.Output,
                    parseResult.InvocationConfiguration.Error,
                    cancellationToken).ConfigureAwait(false);
        });
        return restore;
    }
}
