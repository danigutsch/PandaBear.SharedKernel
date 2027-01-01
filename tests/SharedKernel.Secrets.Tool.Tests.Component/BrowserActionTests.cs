using SharedKernel.Secrets.Review;
using SharedKernel.Terminal.Gui.Testing;
using Terminal.Gui.Input;
using static SharedKernel.Secrets.Tool.Tests.Component.SecretsToolHarness;

namespace SharedKernel.Secrets.Tool.Tests.Component;

/// <summary>Exercises the file browser shortcuts before the outer session opens an editor.</summary>
[Collection(HeadlessTerminal.Collection)]
[Trait(TestTraitNames.CapabilityName, "Secrets")]
public sealed class BrowserActionTests
{
    [Theory]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(false, false)]
    public void Document_review_requires_a_selection_and_rules_are_available_in_an_empty_repository(bool present, bool rules)
    {
        // Arrange
        using var root = SecretsToolScenario.Unconfigured();
        if (present)
        {
            root.Write("test.age", "age-encryption.org/v1\nexample");
        }

        var repository = Engine(root.Root);
        var cancellation = TestContext.Current.CancellationToken;
        using var app = HeadlessTerminal.Start();
        using var window = new SecretsBrowserWindow(repository, repository.BrowseFiles(cancellation), null, "Select a file.", cancellation);
        var token = app.Begin(window).ShouldNotBeNull();

        // Act
        HeadlessTerminal.Press(app, rules ? Key.F4 : Key.F2);

        // Assert
        window.Request.Action.ShouldBe(rules ? BrowserAction.EditRules : present ? BrowserAction.EditFile : BrowserAction.Close);
        window.Request.File.ShouldBe(present ? "test.age" : null);
        app.End(token);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Move_requires_a_selected_file_and_space_for_the_destination_prompt(bool present)
    {
        // Arrange
        using var root = SecretsToolScenario.Unconfigured();
        if (present)
        {
            root.Write("test.age", "age-encryption.org/v1\nfixture");
        }

        var repository = Engine(root.Root);
        var token = TestContext.Current.CancellationToken;

        // Act
        using var app = HeadlessTerminal.Start();

        // Assert
        app.Driver.ShouldNotBeNull().SetScreenSize(42, 10);
        using var window = new SecretsBrowserWindow(repository, repository.BrowseFiles(token), null, "Select a file.", token);
        var running = app.Begin(window).ShouldNotBeNull();

        HeadlessTerminal.Press(app, Key.F3);

        app.TopRunnable.ShouldBeSameAs(window);
        window.StopRequested.ShouldBeFalse();
        window.Request.Action.ShouldBe(BrowserAction.Close);
        if (present)
        {
            string labels = string.Join(' ', window.SubViews.OfType<global::Terminal.Gui.Views.Label>().Select(static label => label.Text));
            labels.ShouldContain("too small", StringComparison.Ordinal);
        }
        app.End(running);
    }

    [Fact]
    public void Moving_keeps_the_renamed_file_selected_after_browser_refresh()
    {
        // Arrange
        using var root = SecretsToolScenario.Unconfigured();
        root.Write("test.age", "age-encryption.org/v1\nexample");
        var repository = Engine(root.Root);
        var cancellation = TestContext.Current.CancellationToken;
        using var app = HeadlessTerminal.Start();
        app.Driver.ShouldNotBeNull().SetScreenSize(80, 24);
        using var window = new SecretsBrowserWindow(repository, repository.BrowseFiles(cancellation), "test.age", "Select a file.", cancellation);
        var token = app.Begin(window).ShouldNotBeNull();
        app.Iteration += (_, _) =>
        {
            if (app.TopRunnable is SecretFileMoveDialog dialog)
            {
                HeadlessTerminal.Type(app, "renamed.age");
                HeadlessTerminal.Press(app, Key.Enter);
                app.RequestStop(dialog);
            }
        };

        // Act
        HeadlessTerminal.Press(app, Key.F3);

        // Assert
        window.Request.ShouldBe((BrowserAction.Moved, "renamed.age"));
        File.Exists(root.PathOf("renamed.age")).ShouldBeTrue();
        app.End(token);
    }
}
