using System.CommandLine;
using SharedKernel.CommandLine;

namespace SharedKernel.Secrets.Tool;

/// <summary>Builds the commands on the declared credentials of <c>.config/sharedkernel-secrets-registry.json</c>.</summary>
internal static class RegistryCommands
{
    /// <summary>Creates the <c>registry</c> command group.</summary>
    public static Command Create(RootOption rootOption, SecretsEnvironment environment)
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
        return new Command("registry", "Work with the credentials that .config/sharedkernel-secrets-registry.json declares.") { status };
    }
}
