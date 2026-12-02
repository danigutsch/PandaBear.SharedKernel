using SharedKernel.Terminal.Gui;
using Terminal.Gui.App;

namespace SharedKernel.Secrets.Tool;

/// <summary>Runs the browser, or lists the same metadata when the terminal is redirected.</summary>
internal static class SecretsBrowser
{
    /// <summary>Opens the terminal browser or writes the same metadata as a plain text list.</summary>
    public static Task<int> Run(
        SecretsRepository repository,
        bool isTerminal,
        TextWriter output,
        CancellationToken cancellationToken)
    {
        IReadOnlyList<string> files = repository.BrowseFiles(cancellationToken);
        return isTerminal
            ? Task.FromResult(RunWindow(repository, files, cancellationToken))
            : WriteList(repository, files, output, cancellationToken);
    }

    private static int RunWindow(SecretsRepository repository, IReadOnlyList<string> files, CancellationToken cancellationToken)
    {
        using IApplication app = Application.Create();
        app.Init();
        using var window = new SecretsBrowserWindow(repository, files, cancellationToken);
        using CancellationTokenRegistration registration = cancellationToken.Register(() => app.Invoke(() => app.RequestStop(window)));
        if (!cancellationToken.IsCancellationRequested)
        {
            app.Run(window, null);
        }

        cancellationToken.ThrowIfCancellationRequested();
        return SecretsExitCodes.Success;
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

        int exitCode = SecretsExitCodes.Success;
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
                exitCode = SecretsExitCodes.Failure;
            }
        }

        return exitCode;
    }
}
