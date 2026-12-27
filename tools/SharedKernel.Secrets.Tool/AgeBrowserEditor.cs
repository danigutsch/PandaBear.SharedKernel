using System.Security.Cryptography;
using System.Text;
using SharedKernel.CodeAnalysis;
using SharedKernel.Processes;
using SharedKernel.Terminal.Gui;
using Terminal.Gui.App;

namespace SharedKernel.Secrets.Tool;

/// <summary>Reveals standalone age text on demand and requires an explicit output audience before saving it.</summary>
internal static class AgeBrowserEditor
{
    private static readonly UTF8Encoding Utf8 = new(false, true);

    /// <summary>Runs the masked text editor and then the output recipient prompt when the editor requests a save.</summary>
    public static async Task<int> Run(SecretsRepository repository, string file, AgeIdentityRef identity, Func<string, Func<string>, string?> edit, TextWriter error, CancellationToken cancellationToken) =>
        await Run(repository, file, identity, edit, () => ChooseRecipients(cancellationToken), error, cancellationToken).ConfigureAwait(false);

    /// <summary>Runs the presenter with the caller's text editor and explicit recipient confirmation.</summary>
    public static async Task<int> Run(SecretsRepository repository, string file, AgeIdentityRef identity, Func<string, Func<string>, string?> edit, Func<AgeRecipientSet?> chooseConfirmedRecipients, TextWriter error, CancellationToken cancellationToken)
    {
        AgeEditSession? session = null;
        bool displayed = false;
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            string? text = edit(TerminalText.OneLine(file), Reveal);
            if (text is null)
            {
                return ToolExitCodes.Success;
            }

            if (!displayed || session is null)
            {
                throw new InvalidOperationException("Reveal the document before editing it.");
            }

            var recipients = chooseConfirmedRecipients();
            if (recipients is null)
            {
                return ToolExitCodes.Success;
            }

            byte[] content = Utf8.GetBytes(text);
            try
            {
                var saved = await session.Save(content, recipients, cancellationToken).ConfigureAwait(false);
                if (saved.IsFailure)
                {
                    throw new InvalidOperationException(saved.ErrorDetails?.Detail ?? "The age file could not be saved.");
                }
            }
            finally
            {
                CryptographicOperations.ZeroMemory(content);
            }

            return ToolExitCodes.Success;
        }
        catch (Exception exception) when (exception is DecoderFallbackException or EncoderFallbackException)
        {
            await error.WriteLineAsync("Only UTF-8 text can be edited in the terminal.".AsMemory(), cancellationToken).ConfigureAwait(false);
            return ToolExitCodes.NoResult;
        }
        catch (InvalidOperationException exception)
        {
            await error.WriteLineAsync(TerminalText.OneLine(exception.Message).AsMemory(), cancellationToken).ConfigureAwait(false);
            return ToolExitCodes.NoResult;
        }
        finally
        {
            session?.Dispose();
        }

        [RuleExemption(RuleIds.SKSTYLE036, "The terminal calls this when the operator asks to reveal the text, on its own loop, which takes a synchronous function.")]
        string Reveal()
        {
            if (session is null)
            {
                var opened = repository.OpenAgeDocument(file, identity, cancellationToken).GetAwaiter().GetResult();
                session = opened.IsSuccess ? opened.Value : throw new InvalidOperationException(opened.ErrorDetails?.Detail ?? "Decryption failed.");
            }

            var revealed = Utf8.GetString(session.Content.AsSpan());
            if (revealed.Any(static c => char.IsControl(c) && c is not ('\n' or '\r' or '\t')))
            {
                throw new InvalidOperationException("Only plain text can be displayed in the terminal editor.");
            }

            displayed = true;
            return revealed;
        }
    }

    private static AgeRecipientSet? ChooseRecipients(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using IApplication app = Application.Create();
        app.Init();
        using var dialog = new AgeRecipientsDialog();
        using var registration = cancellationToken.Register(() => app.Invoke(() => app.RequestStop(dialog)));
        if (!cancellationToken.IsCancellationRequested)
        {
            app.Run(dialog, null);
        }

        cancellationToken.ThrowIfCancellationRequested();
        return dialog.Result;
    }
}
