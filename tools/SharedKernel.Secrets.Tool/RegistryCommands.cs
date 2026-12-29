using System.CommandLine;
using SharedKernel.CommandLine;
using SharedKernel.Processes;

namespace SharedKernel.Secrets.Tool;

/// <summary>Builds the commands on the declared credentials of <c>.config/sharedkernel-secrets-registry.json</c>.</summary>
internal static class RegistryCommands
{
    /// <summary>Creates the <c>registry</c> command group.</summary>
    public static Command Create(RootOption rootOption, FileOption identityOption, SecretsEnvironment environment)
    {
        var dueWithin = new Option<int>("--due-within")
        {
            Description = "Also fail for a credential that reaches its maximum age within this many days, so a scheduled run warns before the date.",
            HelpName = "days",
        };
        var status = new Command("status", "Report every declared credential as present, missing, overdue, or due, and every stored key that nothing declares. Reads names and dates only and decrypts nothing. Fails when anything needs action.")
        {
            rootOption,
            dueWithin,
        };
        SecretsCommandLine.SetRootAction(status, rootOption, environment, async (parseResult, repository, cancellationToken) => await repository.RegistryStatus(
            new RegistryStatusSettings { DueWithinDays = parseResult.GetValue(dueWithin) },
            parseResult.InvocationConfiguration.Output,
            parseResult.InvocationConfiguration.Error,
            cancellationToken).ConfigureAwait(false));
        return new Command("registry", "Work with the credentials that .config/sharedkernel-secrets-registry.json declares.") { status, Set(rootOption, identityOption, environment) };
    }

    private static Command Set(RootOption rootOption, FileOption identityOption, SecretsEnvironment environment)
    {
        var key = new Argument<string>("key") { Description = "The declared key to store the value under." };
        var file = new Option<string>("--file")
        {
            Description = "The declared file of the key, relative to the root. Needed only when more than one file declares the key.",
            HelpName = "path",
        };
        var set = new Command("set", "Store the value from standard input under a declared key and record today's UTC date as the day it changed. Every other value, the data key and the recipients stay. A key that is not declared is refused, and a value that is already stored changes nothing.")
        {
            key,
            file,
            identityOption,
            rootOption,
        };
        SecretsCommandLine.SetRootAction(set, rootOption, environment, async (parseResult, repository, cancellationToken) =>
        {
            if (environment.IsInputTerminal())
            {
                await parseResult.InvocationConfiguration.Error.WriteLineAsync("registry set reads the value from a pipe, and standard input is a terminal. Nothing was read or written.".AsMemory(), cancellationToken).ConfigureAwait(false);
                return ToolExitCodes.NoResult;
            }

            if (await SecretsCommandLine.Identity(parseResult, identityOption, environment, cancellationToken).ConfigureAwait(false) is not { } identity)
            {
                return ToolExitCodes.NoResult;
            }

            return await repository.RegistrySet(
                new RegistrySetSettings
                {
                    Key = parseResult.GetRequiredValue(key),
                    File = parseResult.GetValue(file),
                    IdentityPath = identity,
                    OpenValue = environment.OpenStandardInput,
                },
                parseResult.InvocationConfiguration.Output,
                parseResult.InvocationConfiguration.Error,
                cancellationToken).ConfigureAwait(false);
        });
        return set;
    }
}
