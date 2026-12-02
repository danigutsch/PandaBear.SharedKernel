using System.Diagnostics.CodeAnalysis;
using SharedKernel.Results;
using Terminal.Gui.ViewBase;
using Terminal.Gui.Views;

namespace SharedKernel.Secrets.Tool;

/// <summary>Collects the entire output audience, then presents its canonical form for separate confirmation.</summary>
[SuppressMessage("Usage", "CA2213:Disposable fields should be disposed", Justification = "The dialog owns its subviews.")]
internal sealed class AgeRecipientsDialog : Dialog<AgeRecipientSet>
{
    private readonly TextField recipients;
    private readonly Label instruction;
    private AgeRecipientSet? reviewed;

    /// <summary>Starts with an empty recipient list. Cancelling either step leaves the document intact.</summary>
    internal AgeRecipientsDialog()
    {
        Title = "Recipients for the edited age file";
        Width = Dim.Fill(2);
        Height = Dim.Fill(2);
        instruction = new Label { Width = Dim.Fill(), Height = 2, Text = "Enter every public output recipient, separated by commas. The original recipients are hidden." };
        recipients = new TextField { Y = Pos.Bottom(instruction), Width = Dim.Fill() };
        Add(instruction, recipients);

        var cancel = new Button { Text = "Cancel", IsDefault = true };
        cancel.Accepting += (_, e) =>
        {
            Result = null;
            RequestStop();
            e.Handled = true;
        };
        var next = new Button { Text = "Review recipients" };
        next.Accepting += (_, e) =>
        {
            e.Handled = true;
            if (reviewed is not null)
            {
                Result = reviewed;
                RequestStop();
                return;
            }

            var parsed = Parse(recipients.Text);
            if (parsed.IsFailure)
            {
                instruction.Text = parsed.ErrorDetails?.Detail ?? "Enter a valid set of public recipients.";
                return;
            }

            reviewed = parsed.Value;
            recipients.Text = string.Join(", ", reviewed.Recipients.Select(static item => item.Value));
            recipients.ReadOnly = true;
            instruction.Text = "Review the complete list below. Only these recipients will be able to decrypt the saved file.";
            next.Text = "Encrypt and save";
            cancel.SetFocus();
        };
        AddButton(next);
        AddButton(cancel);
    }

    /// <summary>Parses a comma-separated list of public recipients; rejects an empty or duplicate audience.</summary>
    internal static Result<AgeRecipientSet> Parse(string text)
    {
        List<AgeRecipient> items = [];
        foreach (var line in text.Split(',', StringSplitOptions.TrimEntries))
        {
            var parsed = AgeRecipient.Create(line);
            if (parsed.IsFailure)
            {
                return SharedKernel.Results.Result.Error<AgeRecipientSet>(parsed.ErrorDetails?.Detail ?? "The recipient is invalid.");
            }

            items.Add(parsed.Value);
        }

        return AgeRecipientSet.Create(items);
    }
}
