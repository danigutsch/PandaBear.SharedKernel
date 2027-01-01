using System.CommandLine;
using SharedKernel.Vault.Workflows;

namespace SharedKernel.VaultManager.Tool.Cli;

/// <summary>
/// <c>apply</c>: applies an edited catalog to the vault file it was made from and writes the result as a Bitwarden
/// export, password-protected unless <c>--plaintext</c> is given. It writes nothing while the catalog changes something
/// it may not, or removes something without <c>--allow-removals</c>. With <c>--dry-run</c> it prints every change, by
/// item key and name, and writes nothing.
/// </summary>
internal static class ApplyCommand
{
    /// <summary>Creates the command.</summary>
    /// <param name="environment">Password prompts, terminal state, and clock.</param>
    /// <returns>The command.</returns>
    public static Command Create(VaultEnvironment environment)
    {
        Argument<string> input = CommandSymbols.Input();
        Option<string> catalog = CommandSymbols.FilePath(new Option<string>("--catalog")
        {
            Description = "Edited catalog, made from the input by the catalog command.",
            HelpName = "file",
            Required = true,
        });
        Option<string> output = CommandSymbols.FilePath(new Option<string>("--output", "-o")
        {
            Description = "File to write the edited vault to. It must not be the input or the catalog; an existing file is replaced only with --force.",
            HelpName = "file",
        });
        Option<string> decisions = CommandSymbols.FilePath(new Option<string>("--decisions")
        {
            Description = "Decisions file with the notes decisions the catalog was made with.",
            HelpName = "file",
        });
        var plaintext = new Option<bool>("--plaintext")
        {
            Description = "Write unencrypted Bitwarden JSON instead of a password-protected export. Delete the file after the import.",
        };
        var force = new Option<bool>("--force") { Description = "Replace an existing output file." };
        var dryRun = new Option<bool>("--dry-run") { Description = "Print every change the catalog makes, by item key and name, and write nothing." };
        var allowRemovals = new Option<bool>("--allow-removals")
        {
            Description = "Apply a catalog that removes website addresses, shown text fields, shared notes, or declared folders.",
        };
        var command = new Command("apply", "Apply an edited catalog to the vault it was made from and write a Bitwarden export, protected by a password unless --plaintext is given.")
        {
            input,
            catalog,
            output,
            decisions,
            plaintext,
            force,
            dryRun,
            allowRemovals,
        };
        command.Validators.Add(result =>
        {
            if (result.GetValue(output) is null && !result.GetValue(dryRun))
            {
                result.AddError("apply needs --output <file> unless --dry-run is given.");
            }
        });
        CommandAction.Set(command, environment, (parseResult, prompts, ct) => VaultApply.Run(
            new ApplyArguments(
                parseResult.GetRequiredValue(input),
                parseResult.GetRequiredValue(catalog),
                parseResult.GetValue(output),
                parseResult.GetValue(decisions),
                parseResult.GetValue(plaintext),
                parseResult.GetValue(force),
                parseResult.GetValue(dryRun),
                parseResult.GetValue(allowRemovals)),
            parseResult.InvocationConfiguration.Output,
            parseResult.InvocationConfiguration.Error,
            prompts,
            ct));
        return command;
    }
}
