using SharedKernel.Secrets.Review;
using SharedKernel.Terminal.Gui.Testing;
using Terminal.Gui.App;
using Terminal.Gui.Input;
using Terminal.Gui.Views;

namespace SharedKernel.Secrets.Tool.Tests.Component;

/// <summary>Exercises the two recipient decisions in the actual terminal dialog.</summary>
[Collection(HeadlessTerminal.Collection)]
[Trait(TestTraitNames.CapabilityName, "Secrets")]
public sealed class AgeRecipientsDialogTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void The_complete_recipient_set_must_be_reviewed_then_explicitly_confirmed(bool save)
    {
        // Arrange
        using IApplication app = HeadlessTerminal.Start();
        using var dialog = new AgeRecipientsDialog();
        var token = app.Begin(dialog).ShouldNotBeNull();

        // Act
        var field = dialog.SubViews.OfType<TextField>().ShouldHaveSingleItem();

        // Assert
        field.Text.ShouldBeEmpty();
        field.SetFocus();
        HeadlessTerminal.Type(app, $"{TestRecipients.Second}, {TestRecipients.First}");
        var action = dialog.Buttons.Where(static button => button.Text == "Review recipients").ShouldHaveSingleItem();
        action.SetFocus();
        HeadlessTerminal.Press(app, Key.Enter);
        field.ReadOnly.ShouldBeTrue();
        field.Text.ShouldContain(TestRecipients.First, StringComparison.Ordinal);
        field.Text.ShouldContain(TestRecipients.Second, StringComparison.Ordinal);
        dialog.Result.ShouldBeNull();
        dialog.StopRequested.ShouldBeFalse();

        if (save)
        {
            action.SetFocus();
        }

        HeadlessTerminal.Press(app, Key.Enter);
        app.End(token);
        dialog.StopRequested.ShouldBeTrue();
        if (save)
        {
            dialog.Result.ShouldNotBeNull().Count.ShouldBe(2);
        }
        else
        {
            dialog.Result.ShouldBeNull();
        }
    }
}
