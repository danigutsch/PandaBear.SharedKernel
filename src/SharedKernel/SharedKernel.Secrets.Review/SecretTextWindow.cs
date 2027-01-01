using System.Diagnostics.CodeAnalysis;
using System.Runtime.ExceptionServices;
using System.Text;
using SharedKernel.CodeAnalysis;
using SharedKernel.Terminal.Gui;
using Terminal.Gui.Editor.Document;
using Terminal.Gui.Editor;
using Terminal.Gui.Input;
using Terminal.Gui.ViewBase;
using Terminal.Gui.Views;

namespace SharedKernel.Secrets.Review;

/// <summary>Shows a masked UTF-8 document until the operator explicitly reveals it and confirms edits.</summary>
[SuppressMessage(RuleCategories.Usage, RuleIds.CA2213, Justification = "The window owns its subviews.")]
internal sealed class SecretTextWindow : Window
{
    private readonly Func<string> _reveal;
    private readonly Label _mask;
    private Editor? _text;
    private readonly Label _status;
    private string? _original;
    private ExceptionDispatchInfo? _revealFailure;

    /// <summary>Creates a masked editor without reading its content.</summary>
    public SecretTextWindow(string title, Func<string> reveal)
    {
        Title = title;
        _reveal = reveal;
        _mask = new Label { Width = Dim.Fill(), Text = TerminalText.Mask };
        _status = new Label { X = 0, Y = Pos.AnchorEnd(2), Width = Dim.Fill(), Text = "Content is masked." };
        var commands = new StatusBar();
        commands.Add(new Shortcut(Key.F2, "Reveal / hide", Toggle, string.Empty));
        commands.Add(new Shortcut(Key.S.WithCtrl, "Save", Save, string.Empty));
        commands.Add(new Shortcut(Key.Esc, "Cancel", () => App?.RequestStop(this), string.Empty));
        Add(_mask, _status, commands);
    }

    /// <summary>Gets a confirmed replacement, or null when the operator closes or leaves the document unchanged.</summary>
    public string? SavedText { get; private set; }

    /// <summary>Returns the confirmed text or lets the provider report its original refusal after leaving the terminal.</summary>
    public string? Finish()
    {
        _revealFailure?.Throw();
        return SavedText;
    }

    private void Toggle()
    {
        if (_text?.Document is { } document)
        {
            if (document.Text != _original && !Confirm("Discard edits?", "Mask the document and discard these unsaved edits?"))
            {
                return;
            }

            _original = null;
            Remove(_text);
            _text.Dispose();
            _text = null;
            _mask.Visible = true;
            _status.Text = "Content is masked.";
            return;
        }

        string content;
        try
        {
            content = _reveal();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or DecoderFallbackException)
        {
            _status.Text = "The document could not be opened as UTF-8 text.";
            return;
        }
        catch (InvalidOperationException failure)
        {
            // WHY: the provider owns its diagnostic. Finish hands the refusal back outside the terminal run loop.
            _revealFailure = ExceptionDispatchInfo.Capture(failure);
            App?.RequestStop(this);
            return;
        }

        if (content.Any(static character => char.IsControl(character) && character is not ('\n' or '\r' or '\t')))
        {
            _status.Text = "This document contains control characters and cannot be displayed as text.";
            return;
        }

        _text = new Editor { Width = Dim.Fill(), Height = Dim.Fill(2), Document = new TextDocument(content) };
        Add(_text);
        _mask.Visible = false;
        _original = _text.Document.Text;
        _text.SetFocus();
        _status.Text = "Editing revealed content.";
    }

    private void Save()
    {
        if (_text?.Document is not { } document || App is not { } app)
        {
            return;
        }

        if (_original == document.Text)
        {
            app.RequestStop(this);
            return;
        }

        if (Confirm("Save edits?", "Use the edited text as the replacement document?"))
        {
            SavedText = document.Text;
            app.RequestStop(this);
        }
    }

    private bool Confirm(string title, string message)
    {
        if (App is not { } app)
        {
            return false;
        }

        if (TerminalDialogs.Unavailable(app, 44, 12) is { } unavailable)
        {
            _status.Text = unavailable;
            return false;
        }

        return TerminalDialogs.Confirm(app, title, message);
    }
}
