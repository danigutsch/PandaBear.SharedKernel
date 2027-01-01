using SharedKernel.Processes;
using SharedKernel.Secrets.Review;
using SharedKernel.Terminal.Gui;
using SharedKernel.Terminal.Gui.Testing;
using Terminal.Gui.App;
using Terminal.Gui.Input;
using static SharedKernel.Secrets.Tool.Tests.Component.SecretsToolHarness;

namespace SharedKernel.Secrets.Tool.Tests.Component;

/// <summary>Uses the real terminal browser and synthetic metadata in a headless terminal.</summary>
[Collection(HeadlessTerminal.Collection)]
[Trait(TestTraitNames.CapabilityName, "Secrets")]
public sealed class SecretsBrowserWindowTests
{
    [Fact]
    public void Arrow_keys_show_the_selected_files_rule_and_recipients_with_content_masked()
    {
        // Arrange
        using var repository = SecretsToolScenario.WithOneRecipient();
        repository.Write("archives/sample.age", "synthetic ciphertext");
        repository.Write("secrets/app.sops.yaml", TestRecipients.Yaml([TestRecipients.First]));
        var engine = MetadataRepository(repository.Root);
        var cancellationToken = TestContext.Current.CancellationToken;
        using IApplication app = HeadlessTerminal.Start();
        using var window = new SecretsBrowserWindow(engine, engine.BrowseFiles(cancellationToken), null, "Select an encrypted file.", cancellationToken);
        SessionToken token = app.Begin(window).ShouldNotBeNull();
        string firstFile = window.SelectedFile;

        // Act
        HeadlessTerminal.Press(app, Key.CursorDown);

        // Assert
        firstFile.ShouldBe("archives/sample.age");
        window.SelectedFile.ShouldBe("secrets/app.sops.yaml");
        var details = window.Details.ShouldNotBeNull();
        details[1, 1].ShouldBe("^secrets/");
        details[3, 1].ShouldBe(TestRecipients.First);
        details[4, 1].ShouldBe(TerminalText.Mask);
        app.RequestStop(window);
        app.End(token);
    }

    [Fact]
    public async Task Escape_closes_the_empty_browser()
    {
        // Arrange
        using var directory = SecretsToolScenario.Unconfigured();
        var terminal = new BrowserSession();

        // Act
        int status = await terminal.Run(MetadataRepository(directory.Root), cancel: false);

        // Assert
        status.ShouldBe(ToolExitCodes.Success);
        terminal.Selected.ShouldBe("No encrypted files found.");
    }

    [Fact]
    public async Task Cancellation_while_the_browser_is_open_propagates_to_the_caller()
    {
        // Arrange
        using var directory = SecretsToolScenario.Unconfigured();
        var terminal = new BrowserSession();

        // Act
        await ShouldAssertionExtensions.ShouldThrow<OperationCanceledException>(async () => await terminal.Run(MetadataRepository(directory.Root), cancel: true));

        // Assert
        terminal.Selected.ShouldBe("No encrypted files found.");
    }
}
