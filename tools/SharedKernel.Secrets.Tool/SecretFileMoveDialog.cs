using System.Diagnostics.CodeAnalysis;
using SharedKernel.CodeAnalysis;
using SharedKernel.Terminal.Gui;
using Terminal.Gui.Input;
using Terminal.Gui.Views;

namespace SharedKernel.Secrets.Tool;

/// <summary>Moves the selected ciphertext when the operator submits a new repository-relative path.</summary>
[SuppressMessage(RuleCategories.Usage, RuleIds.CA2213, Justification = "The dialog disposes its subviews.")]
internal sealed class SecretFileMoveDialog : Dialog<string>
{
    private readonly SecretsRepository repository;
    private readonly string source;
    private readonly CancellationToken cancellationToken;
    private readonly TextField destination;
    private readonly Label problem;

    /// <summary>Builds the move prompt for a selected repository file.</summary>
    public SecretFileMoveDialog(SecretsRepository repository, string source, CancellationToken cancellationToken)
    {
        this.repository = repository;
        this.source = source;
        this.cancellationToken = cancellationToken;
        Title = "Move encrypted file";
        Add(new Label { X = 0, Y = 0, Text = $"From {TerminalText.OneLine(source)}" });
        Add(new Label { X = 0, Y = 1, Text = "New repository-relative path" });
        destination = new TextField { X = 0, Y = 2, Width = 60 };
        problem = new Label { X = 0, Y = 3, Width = 60, Height = 2 };
        Add(destination, problem);
        var cancel = new Button { Text = "Cancel" };
        cancel.Accepting += (_, args) =>
        {
            RequestStop();
            args.Handled = true;
        };
        AddButton(cancel);
        AddButton(new Button { Text = "Move" });
    }

    /// <summary>Gets the last refusal displayed in the prompt.</summary>
    public string Problem => problem.Text;

    /// <inheritdoc />
    protected override bool OnAccepting(CommandEventArgs args)
    {
        var moved = repository.MoveFile(source, destination.Text, cancellationToken).GetAwaiter().GetResult();
        if (moved.IsFailure)
        {
            problem.Text = TerminalText.OneLine(moved.ErrorDetails?.Detail ?? "The file could not be moved.");
            destination.SetFocus();
            return true;
        }

        Result = moved.Value;
        RequestStop();
        return false;
    }
}
