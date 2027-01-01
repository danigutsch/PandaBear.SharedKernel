using System.CommandLine;
using SharedKernel.CommandLine;
using SharedKernel.Processes;
using SharedKernel.Secrets.Review;

namespace SharedKernel.Secrets.Tool;

/// <summary>Builds the <c>edit</c> command.</summary>
internal static class EditCommand
{
    /// <summary>Creates the command.</summary>
    /// <param name="rootOption">The option that names the repository.</param>
    /// <param name="identityOption">The option that names the age identity file.</param>
    /// <param name="environment">What the command needs from the outside world.</param>
    public static Command Create(RootOption rootOption, FileOption identityOption, SecretsCommandLine environment)
    {
        var editFile = new Argument<string>("file") { Description = "The encrypted YAML or JSON file, relative to the root." };
        var edit = new Command("edit", "Edit a file's decrypted document in VISUAL or EDITOR through sops edit, which keeps the data key. The plaintext exists only in a private directory under XDG_RUNTIME_DIR, or /dev/shm, which must be memory-backed, and is removed afterwards. Needs a terminal.")
        {
            editFile,
            rootOption,
            identityOption,
        };
        CommandExecution.SetRootAction(edit, rootOption, environment, async (parseResult, repository, ct) =>
        {
            var error = parseResult.InvocationConfiguration.Error;
            if (!environment.IsTerminal())
            {
                await error.WriteLineAsync("edit needs a terminal for the editor. Without one, decrypt the file and encrypt it again instead.".AsMemory(), ct).ConfigureAwait(false);
                return ToolExitCodes.NoResult;
            }

            var editor = NonEmpty(environment.GetEnvironmentVariable("VISUAL")) ?? NonEmpty(environment.GetEnvironmentVariable("EDITOR"));
            if (editor is null)
            {
                await error.WriteLineAsync("No editor: set VISUAL or EDITOR.".AsMemory(), ct).ConfigureAwait(false);
                return ToolExitCodes.NoResult;
            }

            var identity = await CommandExecution.Identity(parseResult, identityOption, environment, ct).ConfigureAwait(false);
            if (identity is null)
            {
                return ToolExitCodes.NoResult;
            }

            return await repository.Edit(
                BrowserEdit.Settings(environment.GetEnvironmentVariable, parseResult.GetValue(editFile)!, identity, editor),
                parseResult.InvocationConfiguration.Output,
                error,
                ct).ConfigureAwait(false);
        });

        return edit;
    }

    private static string? NonEmpty(string? value) => string.IsNullOrWhiteSpace(value) ? null : value;
}
