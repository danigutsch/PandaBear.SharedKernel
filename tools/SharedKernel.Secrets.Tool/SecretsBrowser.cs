using SharedKernel.Processes;
using SharedKernel.Terminal.Gui;
using Terminal.Gui.App;

namespace SharedKernel.Secrets.Tool;

/// <summary>Runs the browser, or lists the same metadata when the terminal is redirected.</summary>
internal static class SecretsBrowser
{
    /// <summary>Opens the terminal browser or writes the same metadata as a plain text list.</summary>
    public static async Task<int> Run(
        SecretsRepository repository,
        bool isTerminal,
        TextWriter output,
        Func<string, CancellationToken, Task<string>> edit,
        CancellationToken cancellationToken)
    {
        if (!isTerminal)
        {
            return await WriteList(repository, repository.BrowseFiles(cancellationToken), output, cancellationToken).ConfigureAwait(false);
        }

        string? selected = null;
        string status = "Select an encrypted file.";
        while (!cancellationToken.IsCancellationRequested)
        {
            var files = repository.BrowseFiles(cancellationToken);
            (var action, selected) = RunWindow(repository, files, selected, status, cancellationToken);
            if (action == BrowserAction.Close)
            {
                return ToolExitCodes.Success;
            }

            status = action switch
            {
                BrowserAction.Moved => "Moved the encrypted file.",
                BrowserAction.EditRules => await BrowserEdit.Rules(repository, cancellationToken).ConfigureAwait(false),
                _ => await edit(selected!, cancellationToken).ConfigureAwait(false),
            };
        }

        cancellationToken.ThrowIfCancellationRequested();
        return ToolExitCodes.Success;
    }

    private static (BrowserAction Action, string? File) RunWindow(SecretsRepository repository, IReadOnlyList<string> files, string? selected, string status, CancellationToken cancellationToken)
    {
        using IApplication app = Application.Create();
        app.Init();
        using var window = new SecretsBrowserWindow(repository, files, selected, status, cancellationToken);
        using var registration = cancellationToken.Register(() => app.Invoke(() => app.RequestStop(window)));
        cancellationToken.ThrowIfCancellationRequested();
        app.Run(window, null);
        cancellationToken.ThrowIfCancellationRequested();
        return window.Request;
    }

    private static async Task<int> WriteList(
        SecretsRepository repository,
        IReadOnlyList<string> files,
        TextWriter output,
        CancellationToken cancellationToken)
    {
        if (files.Count == 0)
        {
            await output.WriteLineAsync("No encrypted files found.".AsMemory(), cancellationToken).ConfigureAwait(false);
        }

        int exitCode = ToolExitCodes.Success;
        foreach (string file in files)
        {
            await output.WriteLineAsync(TerminalText.OneLine(file).AsMemory(), cancellationToken).ConfigureAwait(false);
            var metadata = await repository.InspectFile(file, cancellationToken).ConfigureAwait(false);
            foreach (var row in SecretFileDetails.Rows(metadata))
            {
                await output.WriteLineAsync($"  {row[0]}: {row[1]}".AsMemory(), cancellationToken).ConfigureAwait(false);
            }

            if (metadata.IsFailure)
            {
                exitCode = ToolExitCodes.NoResult;
            }
        }

        return exitCode;
    }
}
