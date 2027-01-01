using SharedKernel.Secrets.Review;
using SharedKernel.Terminal.Gui.Testing;
using Terminal.Gui.App;
using Terminal.Gui.Input;
using static SharedKernel.Secrets.Tool.Tests.Component.SecretsToolHarness;

namespace SharedKernel.Secrets.Tool.Tests.Component;

/// <summary>Exercises the real Move dialog with actual files in a headless terminal.</summary>
[Collection(HeadlessTerminal.Collection)]
[Trait(TestTraitNames.CapabilityName, "Secrets")]
public sealed class SecretFileMoveDialogTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void The_destination_is_published_only_after_an_explicit_move(bool confirm)
    {
        // Arrange
        using var repository = SecretsToolScenario.Unconfigured();
        repository.Write("first.age", "age-encryption.org/v1\nsynthetic envelope");
        using IApplication app = HeadlessTerminal.Start();
        using var dialog = new SecretFileMoveDialog(Engine(repository.Root), "first.age", TestContext.Current.CancellationToken);
        SessionToken token = app.Begin(dialog).ShouldNotBeNull();

        // Act
        HeadlessTerminal.Type(app, "second.age");
        if (!confirm)
        {
            dialog.Buttons.Where(static button => button.Text == "Cancel").ShouldHaveSingleItem().SetFocus();
        }

        HeadlessTerminal.Press(app, Key.Enter);
        app.End(token);

        // Assert
        dialog.Result.ShouldBe(confirm ? "second.age" : null);
        File.Exists(Path.Join(repository.Root, "first.age")).ShouldBe(!confirm);
        File.Exists(Path.Join(repository.Root, "second.age")).ShouldBe(confirm);
    }

    [Fact]
    public void An_occupied_destination_displays_the_refusal_and_keeps_both_files()
    {
        // Arrange
        using var repository = SecretsToolScenario.Unconfigured();
        repository.Write("first.age", "age-encryption.org/v1\nsynthetic envelope");
        repository.Write("already.age", "destination");
        using IApplication app = HeadlessTerminal.Start();
        using var dialog = new SecretFileMoveDialog(Engine(repository.Root), "first.age", TestContext.Current.CancellationToken);
        SessionToken token = app.Begin(dialog).ShouldNotBeNull();

        // Act
        HeadlessTerminal.Type(app, "already.age");
        HeadlessTerminal.Press(app, Key.Enter);
        bool stopped = dialog.StopRequested;
        HeadlessTerminal.Press(app, Key.Esc);
        app.End(token);

        // Assert
        stopped.ShouldBeFalse();
        dialog.Problem.ShouldContain("already exists", StringComparison.Ordinal);
        dialog.Result.ShouldBeNull();
        File.ReadAllText(Path.Join(repository.Root, "already.age")).ShouldBe("destination");
        File.Exists(Path.Join(repository.Root, "first.age")).ShouldBeTrue();
    }
}
