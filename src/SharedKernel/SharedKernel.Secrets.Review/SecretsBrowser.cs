using SharedKernel.Processes;
using SharedKernel.Terminal.Gui;
using Terminal.Gui.App;

namespace SharedKernel.Secrets.Review;

/// <summary>Runs the browser, or lists the same metadata when the terminal is redirected.</summary>
public static class SecretsBrowser
{
    /// <summary>Opens the terminal browser or writes the same metadata as a plain text list.</summary>
    /// <exception cref="ArgumentNullException">A required argument is <see langword="null"/>.</exception>
    public static async Task<int> Run(
        SecretsRepository repository,
        bool isTerminal,
        TextWriter output,
        Func<string, CancellationToken, Task<string>> edit,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(repository);
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(edit);
        if (!isTerminal)
        {
            return await WriteList(repository, repository.BrowseFiles(ct), output, ct).ConfigureAwait(false);
        }

        string? selected = null;
        string status = "Select an encrypted file.";
        while (!ct.IsCancellationRequested)
        {
            var files = repository.BrowseFiles(ct);
            (var action, selected) = RunWindow(repository, files, selected, status, ct);
            if (action == BrowserAction.Close)
            {
                return ToolExitCodes.Success;
            }

            status = action switch
            {
                BrowserAction.Moved => "Moved the encrypted file.",
                BrowserAction.EditRules => await BrowserEdit.Rules(repository, ct).ConfigureAwait(false),
                _ => await edit(selected!, ct).ConfigureAwait(false),
            };
        }

        ct.ThrowIfCancellationRequested();
        return ToolExitCodes.Success;
    }

    private static (BrowserAction Action, string? File) RunWindow(SecretsRepository repository, IReadOnlyList<string> files, string? selected, string status, CancellationToken ct)
    {
        using IApplication app = Application.Create();
        app.Init();
        using var window = new SecretsBrowserWindow(repository, files, selected, status, ct);
        using var registration = ct.Register(() => app.Invoke(() => app.RequestStop(window)));
        ct.ThrowIfCancellationRequested();
        app.Run(window, null);
        ct.ThrowIfCancellationRequested();
        return window.Request;
    }

    private static async Task<int> WriteList(
        SecretsRepository repository,
        IReadOnlyList<string> files,
        TextWriter output,
        CancellationToken ct)
    {
        if (files.Count == 0)
        {
            await output.WriteLineAsync("No encrypted files found.".AsMemory(), ct).ConfigureAwait(false);
        }

        int exitCode = ToolExitCodes.Success;
        foreach (string file in files)
        {
            await output.WriteLineAsync(TerminalText.OneLine(file).AsMemory(), ct).ConfigureAwait(false);
            var metadata = await repository.InspectFile(file, ct).ConfigureAwait(false);
            foreach (var row in SecretFileDetails.Rows(metadata))
            {
                await output.WriteLineAsync($"  {row[0]}: {row[1]}".AsMemory(), ct).ConfigureAwait(false);
            }

            if (metadata.IsFailure)
            {
                exitCode = ToolExitCodes.NoResult;
            }
        }

        return exitCode;
    }
}
