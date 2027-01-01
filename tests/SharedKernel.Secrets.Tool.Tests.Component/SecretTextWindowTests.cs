using SharedKernel.Secrets.Review;
using SharedKernel.Terminal.Gui.Testing;
using Terminal.Gui.Editor;
using Terminal.Gui.Editor.Document;
using Terminal.Gui.Input;
using Terminal.Gui.Views;

namespace SharedKernel.Secrets.Tool.Tests.Component;

/// <summary>Exercises the masked editor with the same keys used in a real terminal.</summary>
[Collection(HeadlessTerminal.Collection)]
[Trait(TestTraitNames.CapabilityName, "Secrets")]
public sealed class SecretTextWindowTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Only_an_explicit_reveal_and_confirmed_change_returns_replacement_text(bool confirm)
    {
        // Arrange
        using var app = HeadlessTerminal.Start();
        int reads = 0;
        using var window = new SecretTextWindow("Test document", () =>
        {
            reads++;
            return "first\nsecond\n";
        });
        var token = app.Begin(window).ShouldNotBeNull();
        int prompts = 0;
        app.Iteration += (_, _) =>
        {
            if (app.TopRunnable is Dialog dialog)
            {
                prompts++;
                if (prompts > 1)
                {
                    app.RequestStop(dialog);
                    return;
                }

                if (confirm)
                {
                    dialog.Buttons[0].SetFocus();
                }

                HeadlessTerminal.Press(app, Key.Enter);
            }
        };

        // Act
        HeadlessTerminal.Press(app, Key.S.WithCtrl);
        int maskedReads = reads;
        HeadlessTerminal.Press(app, Key.F2);
        var editor = window.SubViews.OfType<Editor>().ShouldHaveSingleItem();
        string original = editor.Document.ShouldNotBeNull().Text;
        editor.Document = new TextDocument("changed\nsecond\n");
        HeadlessTerminal.Press(app, Key.S.WithCtrl);

        // Assert
        maskedReads.ShouldBe(0);
        reads.ShouldBe(1);
        original.ShouldBe("first\nsecond\n");
        prompts.ShouldBe(1);
        window.SavedText.ShouldBe(confirm ? "changed\nsecond\n" : null);
        app.End(token);
    }

    [Fact]
    public void Hiding_the_document_removes_the_editor_and_revealing_again_reads_it_afresh()
    {
        // Arrange
        using var app = HeadlessTerminal.Start();
        int reads = 0;
        using var window = new SecretTextWindow("Test document", () => (++reads).ToString(System.Globalization.CultureInfo.InvariantCulture));
        var token = app.Begin(window).ShouldNotBeNull();

        // Act
        HeadlessTerminal.Press(app, Key.F2, Key.F2);
        bool masked = !window.SubViews.OfType<Editor>().Any();
        HeadlessTerminal.Press(app, Key.F2);

        // Assert
        masked.ShouldBeTrue();
        window.SubViews.OfType<Editor>().ShouldHaveSingleItem().Document.ShouldNotBeNull().Text.ShouldBe("2");
        window.SavedText.ShouldBeNull();
        app.End(token);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void An_unreadable_or_binary_document_stays_masked(bool binary)
    {
        // Arrange
        using var app = HeadlessTerminal.Start();
        using var window = new SecretTextWindow("Test document", () => binary ? "example\0data" : throw new IOException("private detail"));
        var token = app.Begin(window).ShouldNotBeNull();

        // Act
        HeadlessTerminal.Press(app, Key.F2, Key.S.WithCtrl);

        // Assert
        window.SubViews.OfType<Editor>().ShouldBeEmpty();
        string.Join('\n', window.SubViews.OfType<Label>().Select(label => label.Text)).ShouldNotContain("private detail", StringComparison.Ordinal);
        window.SavedText.ShouldBeNull();
        app.End(token);
    }

    [Fact]
    public void Hiding_modified_text_in_a_small_terminal_preserves_it_without_opening_a_dialog()
    {
        // Arrange
        using var app = HeadlessTerminal.Start();
        using var window = new SecretTextWindow("Test document", () => "original");
        var token = app.Begin(window).ShouldNotBeNull();
        HeadlessTerminal.Press(app, Key.F2);
        var editor = window.SubViews.OfType<Editor>().ShouldHaveSingleItem();
        editor.Document = new TextDocument("modified");
        app.Driver.ShouldNotBeNull().SetScreenSize(42, 10);
        int prompts = 0;
        app.Iteration += (_, _) =>
        {
            if (app.TopRunnable is Dialog dialog)
            {
                prompts++;
                app.RequestStop(dialog);
            }
        };

        // Act
        HeadlessTerminal.Press(app, Key.F2);

        // Assert
        prompts.ShouldBe(0);
        string status = string.Join(' ', window.SubViews.OfType<Label>().Select(label => label.Text));
        status.ShouldContain("too small", StringComparison.Ordinal);
        editor.Document.Text.ShouldBe("modified");
        window.SavedText.ShouldBeNull();
        app.End(token);
    }

    [Fact]
    public void A_provider_refusal_is_returned_to_the_presenter_after_leaving_the_terminal()
    {
        // Arrange
        using var app = HeadlessTerminal.Start();
        const string reason = "The selected identity could not decrypt the age file.";
        using var window = new SecretTextWindow("Test document", () => throw new InvalidOperationException(reason));
        var token = app.Begin(window).ShouldNotBeNull();

        // Act
        HeadlessTerminal.Press(app, Key.F2);
        app.End(token);

        // Assert
        window.StopRequested.ShouldBeTrue();
        window.SubViews.OfType<Editor>().ShouldBeEmpty();
        string labels = string.Join(' ', window.SubViews.OfType<Label>().Select(label => label.Text));
        labels.ShouldNotContain(reason, StringComparison.Ordinal);
        Action finish = () => window.Finish();
        var failure = finish.ShouldThrow<InvalidOperationException>();
        failure.Message.ShouldBe(reason);
    }
}
