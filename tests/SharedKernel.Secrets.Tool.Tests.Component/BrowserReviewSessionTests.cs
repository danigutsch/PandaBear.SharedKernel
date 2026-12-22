using System.CommandLine;
using SharedKernel.Processes;
using SharedKernel.Secrets.Age;
using Terminal.Gui.Editor;
using SharedKernel.Terminal.Gui.Testing;
using Terminal.Gui.Editor.Document;
using Terminal.Gui.Input;
using Terminal.Gui.Views;
using static SharedKernel.Secrets.Tool.Tests.Component.SecretsToolHarness;

namespace SharedKernel.Secrets.Tool.Tests.Component;

/// <summary>Drives the installed command's browser, editor, recipient prompt and return to the file list.</summary>
[Collection(HeadlessTerminal.Collection)]
[Trait(TestTraitNames.CapabilityName, "Secrets")]
public sealed class BrowserReviewSessionTests
{
    [Fact]
    public async Task Cancelling_the_sops_child_review_discards_revealed_changes()
    {
        // Arrange
        bool revealed = false;

        // Act
        string? replacement = await BrowserSession.Drive(
            () => Task.FromResult(BrowserEdit.ReviewText("SOPS document", () => { revealed = true; return "initial"; })),
            app =>
            {
                if (app.TopRunnable is not SecretTextWindow window || revealed)
                {
                    return;
                }

                window.SubViews.OfType<Editor>().ShouldBeEmpty();
                HeadlessTerminal.Press(app, Key.F2);
                window.SubViews.OfType<Editor>().ShouldHaveSingleItem().Document = new TextDocument("unsaved");
                HeadlessTerminal.Press(app, Key.Esc);
            });

        // Assert
        revealed.ShouldBeTrue();
        replacement.ShouldBeNull();
    }

    [Fact]
    public async Task Cancelling_the_rule_review_after_initialization_preserves_the_original()
    {
        // Arrange
        string config = TestRecipients.Config(1, TestRecipients.First);
        using var root = CreateRepository(config);
        var repository = Engine(root.Path);
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        stop.CancelAfter(TimeSpan.FromSeconds(15));
        bool seen = false;

        // Act
        Func<Task> review = async () => await BrowserSession.Drive(
            async () => await BrowserEdit.Rules(repository, stop.Token),
            app =>
            {
                if (app.TopRunnable is SecretTextWindow && !seen)
                {
                    seen = true;
                    stop.Cancel();
                }
            });

        // Assert
        await review.ShouldThrow<OperationCanceledException>();
        seen.ShouldBeTrue();
        var original = await ReadText(root.Path, SecretsConfigurationFile.RelativePath);
        original.ShouldBe(config);
    }

    [RealAgeTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Cancelling_before_or_during_the_recipient_prompt_preserves_the_original(bool beforeInput)
    {
        // Arrange
        using var root = new TemporaryDirectory();
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        stop.CancelAfter(TimeSpan.FromSeconds(15));
        var setup = await NativeAgeSample.Create(root.Path, "test note"u8.ToArray());
        var path = Path.Join(root.Path, "sample.age");
        var prior = await File.ReadAllBytesAsync(path, stop.Token);
        bool opened = false;

        // Act
        Func<Task> review = async () => await BrowserSession.Drive(
            async () => await AgeBrowserEditor.Run(setup.Repository, "sample.age", setup.Key, (_, reveal) => reveal() + " edited", TextWriter.Null, stop.Token),
            app =>
            {
                if (app.TopRunnable is AgeRecipientsDialog)
                {
                    opened = true;
                    stop.Cancel();
                }
            },
            initialized: beforeInput ? stop.Cancel : null);

        // Assert
        await review.ShouldThrow<OperationCanceledException>();
        opened.ShouldBe(!beforeInput);
        var after = await File.ReadAllBytesAsync(path, TestContext.Current.CancellationToken);
        after.ShouldBe(prior);
    }

    [RealAgeFact]
    public async Task Browser_saves_for_the_confirmed_reader_and_keeps_the_renamed_file_selected()
    {
        // Arrange
        using var root = CreateRepository(TestRecipients.Config(1, TestRecipients.First));
        using var keys = new TemporaryDirectory();
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(30));
        var token = timeout.Token;
        var runner = new SystemToolRunner();
        var provider = new ProcessAgeTool(runner, RealPrograms.Find("age")!, RealPrograms.Find("age-keygen")!);
        var key = AgeIdentityRef.Create(Path.Join(keys.Path, "viewer.key")).Value;
        var generated = await provider.GenerateIdentity(key, token);
        var recipient = generated.Value;
        const string original = "standalone.age";
        const string moved = "moved.age";

        // Act
        using var ciphertext = await runner.Run(new ToolRequest(RealPrograms.Find("age")!, ["-r", recipient.Value], standardInput: "fixture note"u8.ToArray()), token);

        // Assert
        ciphertext.ExitCode.ShouldBe(0);
        await File.WriteAllBytesAsync(Path.Join(root.Path, original), ciphertext.StandardOutput.AsSpan().ToArray(), token);
        string previousRules = await ReadText(root.Path, SecretsConfigurationFile.RelativePath);
        var environment = new SecretsEnvironment(root.Path, PathExecutableResolver.Default, runner, () => Stream.Null, () => Stream.Null, _ => null, () => true);
        var command = SecretsCommandLine.Create(environment).Parse(["browse", "--root", root.Path, "--identity", key.Path]);

        using var errors = new InvariantStringWriter();
        int step = 0;
        List<string> observed = [];
        int code = await BrowserSession.Drive(
            async () => await command.InvokeAsync(new InvocationConfiguration { Error = errors, Output = TextWriter.Null, ProcessTerminationTimeout = null }, token),
            app =>
            {
                string state = $"{step}:{app.TopRunnable?.GetType().Name}";
                if (observed.LastOrDefault() != state && observed.Count < 32)
                {
                    observed.Add(state);
                }

                switch (step, app.TopRunnable)
                {
                    case (0, SecretsBrowserWindow first):
                        first.SelectedFile.ShouldBe(original);
                        step++;
                        HeadlessTerminal.Press(app, Key.F2);
                        break;
                    case (1, SecretTextWindow edit):
                        edit.SubViews.OfType<Editor>().ShouldBeEmpty();
                        HeadlessTerminal.Press(app, Key.F2);
                        var editor = edit.SubViews.OfType<Editor>().ShouldHaveSingleItem();
                        editor.Document.ShouldNotBeNull().Text.ShouldBe("fixture note");
                        editor.Document = new TextDocument("reviewed note");
                        step++;
                        HeadlessTerminal.Press(app, Key.S.WithCtrl);
                        break;
                    case (2, Dialog confirm):
                        confirm.Title.ShouldBe("Save edits?");
                        step++;
                        confirm.Buttons[0].SetFocus();
                        HeadlessTerminal.Press(app, Key.Enter);
                        break;
                    case (3, AgeRecipientsDialog empty):
                        var emptyField = empty.SubViews.OfType<TextField>().ShouldHaveSingleItem();
                        emptyField.Text.ShouldBeEmpty();
                        empty.Buttons[0].SetFocus();
                        step++;
                        HeadlessTerminal.Press(app, Key.Enter);
                        break;
                    case (4, AgeRecipientsDialog correcting):
                        var corrected = correcting.SubViews.OfType<TextField>().ShouldHaveSingleItem();
                        corrected.ReadOnly.ShouldBeFalse();
                        corrected.Text = recipient.Value;
                        correcting.Buttons[0].SetFocus();
                        step++;
                        HeadlessTerminal.Press(app, Key.Enter);
                        break;
                    case (5, AgeRecipientsDialog reviewed):
                        reviewed.SubViews.OfType<TextField>().ShouldHaveSingleItem().ReadOnly.ShouldBeTrue();
                        reviewed.Buttons[0].Text.ShouldBe("Encrypt and save");
                        reviewed.Buttons[0].SetFocus();
                        step++;
                        HeadlessTerminal.Press(app, Key.Enter);
                        reviewed.Result.ShouldNotBeNull().Count.ShouldBe(1);
                        reviewed.StopRequested.ShouldBeTrue();
                        break;
                    case (6, SecretsBrowserWindow afterSave):
                        afterSave.SelectedFile.ShouldBe(original);
                        step++;
                        HeadlessTerminal.Press(app, Key.F3);
                        break;
                    case (7, SecretFileMoveDialog):
                        step++;
                        HeadlessTerminal.Type(app, moved);
                        HeadlessTerminal.Press(app, Key.Enter);
                        break;
                    case (8, SecretsBrowserWindow afterMove):
                        afterMove.SelectedFile.ShouldBe(moved);
                        step++;
                        HeadlessTerminal.Press(app, Key.F4);
                        break;
                    case (9, SecretTextWindow rules):
                        rules.SubViews.OfType<Editor>().ShouldBeEmpty();
                        HeadlessTerminal.Press(app, Key.F2);
                        rules.SubViews.OfType<Editor>().ShouldHaveSingleItem().Document.ShouldNotBeNull().Text.ShouldContain("minimumRecipients", StringComparison.Ordinal);
                        step++;
                        HeadlessTerminal.Press(app, Key.S.WithCtrl);
                        break;
                    case (10, SecretsBrowserWindow final):
                        final.SelectedFile.ShouldBe(moved);
                        step++;
                        HeadlessTerminal.Press(app, Key.Esc);
                        break;
                }
            });

        step.ShouldBe(11, string.Join(" > ", observed) + "\n" + errors);
        code.ShouldBe(0, errors.ToString());
        File.Exists(Path.Join(root.Path, original)).ShouldBeFalse();
        var encrypted = await File.ReadAllBytesAsync(Path.Join(root.Path, moved), token);
        var decrypted = await provider.Decrypt(key, encrypted, token);
        using var clear = decrypted.Value;
        clear.RevealUtf8().ShouldBe("reviewed note");
        string unchangedRules = await ReadText(root.Path, SecretsConfigurationFile.RelativePath);
        unchangedRules.ShouldBe(previousRules);
    }
}
