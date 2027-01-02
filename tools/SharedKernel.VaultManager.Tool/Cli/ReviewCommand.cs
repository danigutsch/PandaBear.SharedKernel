using System.CommandLine;
using SharedKernel.Processes;
using SharedKernel.Vault.Review;
using SharedKernel.Vault.Workflows;

namespace SharedKernel.VaultManager.Tool.Cli;

/// <summary>
/// <c>review</c>: opens the full-screen review UI on the inputs. It refuses to start unless standard input and output are
/// terminals, checks the files and inputs as <c>merge</c> does, and asks for input passwords on the console before the UI
/// starts. The UI saves decisions and writes the merged vault; its password is asked inside the UI.
/// </summary>
internal static class ReviewCommand
{
    /// <summary>Creates the command for the terminal of the current process.</summary>
    /// <param name="environment">Password prompts, terminal state, and clock.</param>
    /// <returns>The command.</returns>
    public static Command Create(VaultEnvironment environment) => Create(environment, ReviewTerminal.Console);

    /// <summary>Creates the command for a terminal.</summary>
    /// <param name="environment">Password prompts, terminal state, and clock.</param>
    /// <param name="terminal">Terminal that runs the review UI.</param>
    /// <returns>The command.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="environment"/> or <paramref name="terminal"/> is <see langword="null"/>.</exception>
    public static Command Create(VaultEnvironment environment, ReviewTerminal terminal)
    {
        ArgumentNullException.ThrowIfNull(environment);
        ArgumentNullException.ThrowIfNull(terminal);

        Argument<string[]> inputs = CommandSymbols.Inputs();
        Option<string> decisions = CommandSymbols.FilePath(new Option<string>("--decisions")
        {
            Description = "Decisions file to start from and to save to, readable only by you. Without it, decisions cannot be saved.",
            HelpName = "file",
        });
        Option<string> output = CommandSymbols.FilePath(new Option<string>("--output", "-o")
        {
            Description = "File to write the merged vault to. It must not be an input; an existing file is replaced only with --force. Without it, the merged vault cannot be written.",
            HelpName = "file",
        });
        var plaintext = new Option<bool>("--plaintext")
        {
            Description = "Write unencrypted Bitwarden JSON instead of a password-protected export. Delete the file after the import.",
        };
        var force = new Option<bool>("--force") { Description = "Replace an existing output file." };
        var command = new Command("review", "Review groups, field differences, and findings in a full-screen terminal UI, save decisions, and write the merged vault.")
        {
            inputs,
            decisions,
            output,
            plaintext,
            force,
        };
        command.Validators.Add(result =>
        {
            if (result.GetValue(output) is null && (result.GetValue(plaintext) || result.GetValue(force)))
            {
                result.AddError("--plaintext and --force apply to the merged vault; give --output <file> or leave them out.");
            }
        });
        command.SetAction(async (parseResult, ct) => await Run(
            new ReviewArguments(
                parseResult.GetRequiredValue(inputs),
                parseResult.GetValue(decisions),
                parseResult.GetValue(output),
                parseResult.GetValue(plaintext),
                parseResult.GetValue(force)),
            parseResult.InvocationConfiguration,
            environment,
            terminal,
            ct).ConfigureAwait(false));
        return command;
    }

    private static async Task<int> Run(ReviewArguments arguments, InvocationConfiguration invocation, VaultEnvironment environment, ReviewTerminal terminal, CancellationToken ct)
    {
        TextWriter error = invocation.Error;
        if (!environment.IsInteractive || !terminal.OutputIsTerminal())
        {
            await error.WriteLineAsync("The review UI needs a terminal, and standard input or output is not one. To decide without the UI, run merge with --decisions <file> and edit the pending entries of that file.".AsMemory(), CancellationToken.None).ConfigureAwait(false);
            return ToolExitCodes.NoResult;
        }

        var prompts = new PasswordPrompts(environment, ct);

        // WHY: The checks, the password prompts, and reading the inputs block on the terminal and the file system. They run on
        // the thread pool, so Ctrl+C ends the command at once, as it does for the other commands.
        (int exitCode, ReviewWorkspace? workspace) = await Task.Run(
            () => CommandAction.Guard(error, prompts, () => VaultReview.Prepare(arguments, prompts, error, ct), static code => (code, null), ct),
            ct).WaitAsync(ct).ConfigureAwait(false);
        if (workspace is null)
        {
            return exitCode;
        }

        // WHY: The UI restores the terminal before it returns, also when the token is canceled, so the command waits for it
        // instead of ending with the terminal still in the UI's mode.
        exitCode = await Task.Run(() => CommandAction.Guard(error, prompts, () => terminal.Run(workspace, ct), static code => code, ct), CancellationToken.None).ConfigureAwait(false);
        VaultReview.Summarize(invocation.Output, error, workspace);
        return exitCode;
    }
}
