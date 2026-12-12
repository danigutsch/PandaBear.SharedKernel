using SharedKernel.SecretScanning;
using SharedKernel.Testing;
using SharedKernel.Vault.Bitwarden;
using SharedKernel.Vault.Matching;
using SharedKernel.Vault.Merge;
using SharedKernel.Vault.Model;
using SharedKernel.Vault.Pipeline;
using SharedKernel.Vault.Review;
using SharedKernel.VaultManager.Tool.Review;
using SharedKernel.VaultManager.Tool.Tests.Component.Pipeline;
using SharedKernel.Terminal.Gui.Testing;
using Terminal.Gui.App;
using Terminal.Gui.Input;
using static SharedKernel.VaultManager.Tool.Tests.Component.Review.ReviewVaults;

namespace SharedKernel.VaultManager.Tool.Tests.Component.Review;

/// <summary>Drives the review window headlessly with injected keys and checks the review state and the dialogs asked.</summary>
[Collection(HeadlessTerminal.Collection)]
public sealed class ReviewWindowTests : IDisposable
{
    private const string NotesPassword = "Gh-notes-Passw0rd!";
    private readonly TemporaryDirectory temporaryDirectory = new();

    private string DirectoryPath => temporaryDirectory.Path;

    /// <inheritdoc />
    public void Dispose() => temporaryDirectory.Dispose();

    [Fact]
    public void Enter_takes_the_value_of_the_selected_member_column()
    {
        // Arrange
        var workspace = Workspace(ConflictingLogins(DirectoryPath));
        string groupKey = GroupOf(workspace.Session, KeeperKey).Key;
        int passwordRow = ReviewRows.Field(workspace.Session, groupKey, FieldPaths.LoginPassword);
        using IApplication app = HeadlessTerminal.Start();
        using var window = new ReviewWindow(workspace, new FakeDialogs());
        SessionToken token = app.Begin(window).ShouldNotBeNull();

        // Act
        HeadlessTerminal.Press(app, ReviewKeys.Fields.Key);
        HeadlessTerminal.Press(app, Key.CursorDown, passwordRow);
        HeadlessTerminal.Press(app, Key.CursorRight, ReviewKeys.ChooseMember.Key);
        app.End(token);

        // Assert
        workspace.Session.Decisions.Find(groupKey, FieldPaths.LoginPassword).ShouldBe(FieldChoice.Member(FieldPaths.LoginPassword, BitwardenKey));
        workspace.Session.Pending.IsEmpty.ShouldBeTrue();
    }

    [Fact]
    public void Pressing_a_takes_the_selected_member_for_every_conflicting_field()
    {
        // Arrange
        VaultItem keeper = KeeperLogin("rec-1", "Example", "alice", KeeperPassword, "https://example.com") with
        {
            Notes = "fixture keeper notes"
        };
        VaultItem bitwarden = BitwardenLogin("bw-1", "Example account", "alice", BitwardenPassword, "https://example.com") with
        {
            Notes = "fixture bitwarden notes"
        };
        var workspace = Workspace(Scan(DirectoryPath, keeper, bitwarden));
        using IApplication app = HeadlessTerminal.Start();
        using var window = new ReviewWindow(workspace, new FakeDialogs());
        SessionToken token = app.Begin(window).ShouldNotBeNull();

        // Act
        HeadlessTerminal.Press(app, ReviewKeys.Fields.Key, Key.CursorRight, ReviewKeys.ChooseForConflicts.Key);
        app.End(token);

        // Assert
        workspace.Session.Decisions.Groups.ShouldHaveSingleItem().Choices.ShouldBe(
        [
            FieldChoice.Member(FieldPaths.Name, OriginKey(bitwarden)),
            FieldChoice.Member(FieldPaths.Notes, OriginKey(bitwarden)),
            FieldChoice.Member(FieldPaths.LoginPassword, OriginKey(bitwarden)),
        ]);
    }

    [Fact]
    public void Pressing_e_drops_the_selected_field_and_delete_removes_the_decision()
    {
        // Arrange
        var workspace = Workspace(ConflictingLogins(DirectoryPath));
        string groupKey = GroupOf(workspace.Session, KeeperKey).Key;
        using IApplication app = HeadlessTerminal.Start();
        using var window = new ReviewWindow(workspace, new FakeDialogs());
        SessionToken token = app.Begin(window).ShouldNotBeNull();

        // Act
        HeadlessTerminal.Press(app, ReviewKeys.Fields.Key);
        HeadlessTerminal.Press(app, Key.CursorDown, ReviewRows.Field(workspace.Session, groupKey, FieldPaths.LoginPassword));
        HeadlessTerminal.Press(app, ReviewKeys.ChooseEmpty.Key);
        FieldChoice? dropped = workspace.Session.Decisions.Find(groupKey, FieldPaths.LoginPassword);
        HeadlessTerminal.Press(app, ReviewKeys.ClearChoice.Key);
        app.End(token);

        // Assert
        dropped.ShouldBe(FieldChoice.Empty(FieldPaths.LoginPassword));
        workspace.Session.Decisions.Find(groupKey, FieldPaths.LoginPassword).ShouldBeNull();
        workspace.Session.Pending.Fields.ShouldHaveSingleItem().FieldPath.ShouldBe(FieldPaths.LoginPassword);
    }

    [Fact]
    public void Pressing_v_reveals_and_masks_the_selected_field()
    {
        // Arrange
        var workspace = Workspace(ConflictingLogins(DirectoryPath));
        string groupKey = GroupOf(workspace.Session, KeeperKey).Key;
        using IApplication app = HeadlessTerminal.Start();
        using var window = new ReviewWindow(workspace, new FakeDialogs());
        SessionToken token = app.Begin(window).ShouldNotBeNull();

        // Act
        HeadlessTerminal.Press(app, ReviewKeys.Fields.Key);
        HeadlessTerminal.Press(app, Key.CursorDown, ReviewRows.Field(workspace.Session, groupKey, FieldPaths.LoginPassword));
        HeadlessTerminal.Press(app, ReviewKeys.Reveal.Key);
        var revealed = FieldOf(workspace.Session, groupKey, FieldPaths.LoginPassword);
        HeadlessTerminal.Press(app, ReviewKeys.Reveal.Key);
        app.End(token);

        // Assert
        revealed.Values.ShouldBe([KeeperPassword, BitwardenPassword]);
        FieldOf(workspace.Session, groupKey, FieldPaths.LoginPassword).Values.ShouldBe([ReviewText.Mask, ReviewText.Mask]);
        workspace.Session.IsDirty.ShouldBeFalse();
    }

    [Fact]
    public void Pressing_s_splits_the_selected_member_out_of_its_group()
    {
        // Arrange
        var workspace = Workspace(ConflictingLogins(DirectoryPath));
        using IApplication app = HeadlessTerminal.Start();
        using var window = new ReviewWindow(workspace, new FakeDialogs());
        SessionToken token = app.Begin(window).ShouldNotBeNull();

        // Act
        HeadlessTerminal.Press(app, ReviewKeys.Fields.Key, Key.CursorRight, ReviewKeys.Split.Key);
        app.End(token);

        // Assert
        workspace.Session.Decisions.Overrides.Splits.ShouldBe([new OriginKeyPair(BitwardenKey, KeeperKey)]);
        workspace.Session.Groups(GroupFilter.All, null).Count.ShouldBe(2);
        window.SelectedGroup.ShouldNotBeNull().MemberKeys.ShouldBe([KeeperKey]);
    }

    [Fact]
    public void Notes_keys_decide_on_the_selected_member_and_the_share_key_asks_before_sharing_the_rest()
    {
        // Arrange
        VaultItem wifi = KeeperNote("rec-3", "Wifi", "fixture wifi note");
        VaultItem router = KeeperNote("rec-4", "Router", "fixture router note");
        var workspace = Workspace(Scan(DirectoryPath, wifi, router));
        var dialogs = new FakeDialogs { ConfirmAnswer = true };
        using IApplication app = HeadlessTerminal.Start();
        using var window = new ReviewWindow(workspace, dialogs);
        SessionToken token = app.Begin(window).ShouldNotBeNull();
        string selected = window.SelectedGroup.ShouldNotBeNull().MemberKeys.ShouldHaveSingleItem();
        string other = selected == OriginKey(wifi) ? OriginKey(router) : OriginKey(wifi);

        // Act
        HeadlessTerminal.Press(app, ReviewKeys.Fields.Key, ReviewKeys.HideMemberNotes.Key, ReviewKeys.ShareNotes.Key);
        app.End(token);

        // Assert
        dialogs.Confirmations.ShouldBe(["Share notes"]);
        workspace.Session.Decisions.FindNotes(selected).ShouldBe(NotesDecision.Hidden);
        workspace.Session.Decisions.FindNotes(other).ShouldBe(NotesDecision.Share);
    }

    [Fact]
    public void Finding_keys_accept_reject_clear_and_reveal_the_selected_finding()
    {
        // Arrange
        VaultItem github = CodesAndPasswordInNotes("rec-github", PipelineSecrets.GitHubRecoveryCodes(700), NotesPassword);
        var workspace = Workspace(Scan(DirectoryPath, github));
        string groupKey = GroupOf(workspace.Session, OriginKey(github)).Key;
        var proposed = workspace.Session.Findings(groupKey).ShouldHaveSingleItem(finding => finding.Kind == SecretKind.Password);
        using IApplication app = HeadlessTerminal.Start();
        using var window = new ReviewWindow(workspace, new FakeDialogs());
        SessionToken token = app.Begin(window).ShouldNotBeNull();

        // Act
        HeadlessTerminal.Press(app, ReviewKeys.Findings.Key);
        HeadlessTerminal.Press(app, Key.CursorDown, ReviewRows.Finding(workspace.Session, groupKey, proposed.FindingId));
        HeadlessTerminal.Press(app, ReviewKeys.Accept.Key);
        FindingDecision? accepted = workspace.Session.Decisions.FindFinding(OriginKey(github), proposed.FindingId);
        HeadlessTerminal.Press(app, ReviewKeys.Reject.Key);
        FindingDecision? rejected = workspace.Session.Decisions.FindFinding(OriginKey(github), proposed.FindingId);
        HeadlessTerminal.Press(app, ReviewKeys.ClearFinding.Key, ReviewKeys.RevealFinding.Key);
        app.End(token);

        // Assert
        accepted.ShouldBe(FindingDecision.Accepted);
        rejected.ShouldBe(FindingDecision.Rejected);
        workspace.Session.Decisions.FindFinding(OriginKey(github), proposed.FindingId).ShouldBeNull();
        var shown = workspace.Session.Findings(groupKey).ShouldHaveSingleItem(finding => finding.FindingId == proposed.FindingId);
        shown.IsRevealed.ShouldBeTrue();
        shown.Value.ShouldContain(NotesPassword, StringComparison.Ordinal);
    }

    [Fact]
    public void Pressing_m_and_l_links_the_marked_group_with_the_selected_group()
    {
        // Arrange
        VaultItem keeper = KeeperLogin("rec-1", "GitHub", "alice", KeeperPassword, "https://github.com", PipelineInputs.KeeperModified);
        VaultItem bitwarden = BitwardenLogin("bw-1", "GitHub work", "alice.work", KeeperPassword, "https://github.com", PipelineInputs.BitwardenRevision);
        var workspace = Workspace(Scan(DirectoryPath, keeper, bitwarden));
        using IApplication app = HeadlessTerminal.Start();
        using var window = new ReviewWindow(workspace, new FakeDialogs());
        SessionToken token = app.Begin(window).ShouldNotBeNull();

        // Act
        HeadlessTerminal.Press(app, ReviewKeys.Groups.Key, ReviewKeys.Mark.Key);
        string? marked = window.MarkedOriginKey;
        HeadlessTerminal.Press(app, Key.CursorDown, ReviewKeys.Link.Key);
        app.End(token);

        // Assert
        marked.ShouldBe(OriginKey(keeper));
        window.MarkedOriginKey.ShouldBeNull();
        workspace.Session.Decisions.Overrides.Links.ShouldBe([new OriginKeyPair(OriginKey(keeper), OriginKey(bitwarden))]);
        window.SelectedGroup.ShouldNotBeNull().MemberKeys.ShouldBe([OriginKey(keeper), OriginKey(bitwarden)]);
    }

    [Fact]
    public void F7_changes_the_filter_and_the_search_field_narrows_the_groups()
    {
        // Arrange
        var workspace = Workspace(Scan(
            DirectoryPath,
            KeeperLogin("rec-1", "Example", "alice", KeeperPassword, "https://example.com"),
            BitwardenLogin("bw-1", "Example", "alice", BitwardenPassword, "https://example.com"),
            KeeperNote("rec-2", "Wifi", "fixture wifi note")));
        using IApplication app = HeadlessTerminal.Start();
        using var window = new ReviewWindow(workspace, new FakeDialogs());
        SessionToken token = app.Begin(window).ShouldNotBeNull();

        // Act
        int all = window.ShownGroups.Count;
        HeadlessTerminal.Press(app, ReviewKeys.NextFilter.Key);
        GroupFilter filter = window.Filter;
        string[] pending = [.. window.ShownGroups.Select(group => group.Name)];
        HeadlessTerminal.Press(app, ReviewKeys.NextFilter.Key, 6);
        GroupFilter wrapped = window.Filter;
        HeadlessTerminal.Press(app, ReviewKeys.Search.Key);
        HeadlessTerminal.Type(app, "WIFI");
        app.End(token);

        // Assert
        all.ShouldBe(2);
        filter.ShouldBe(GroupFilter.Pending);
        pending.ShouldBe(["Example"]);
        wrapped.ShouldBe(GroupFilter.All);
        window.ShownGroups.ShouldHaveSingleItem().Name.ShouldBe("Wifi");
        window.SelectedGroup.ShouldNotBeNull().Name.ShouldBe("Wifi");
    }

    [Fact]
    public void Ctrl_s_saves_the_decisions_file()
    {
        // Arrange
        string decisionsPath = Path.Combine(DirectoryPath, "decisions.json");
        var workspace = Workspace(ConflictingLogins(DirectoryPath), files: new ReviewFiles(decisionsPath, null));
        workspace.Session.ChooseMember(GroupOf(workspace.Session, KeeperKey).Key, FieldPaths.LoginPassword, KeeperKey);
        var dialogs = new FakeDialogs();
        using IApplication app = HeadlessTerminal.Start();
        using var window = new ReviewWindow(workspace, dialogs);
        SessionToken token = app.Begin(window).ShouldNotBeNull();

        // Act
        HeadlessTerminal.Press(app, ReviewKeys.Save.Key);
        app.End(token);

        // Assert
        workspace.Session.IsDirty.ShouldBeFalse();
        DecisionsFile.Read(decisionsPath).Find(GroupOf(workspace.Session, KeeperKey).Key, FieldPaths.LoginPassword).ShouldBe(FieldChoice.Member(FieldPaths.LoginPassword, KeeperKey));
        dialogs.Errors.ShouldBeEmpty();
        dialogs.QuitQuestions.ShouldBeEmpty();
    }

    [Fact]
    public void Ctrl_w_asks_for_the_export_password_and_writes_the_merged_vault()
    {
        // Arrange
        string output = Path.Combine(DirectoryPath, "merged.json");
        var workspace = Workspace(ConflictingLogins(DirectoryPath), files: new ReviewFiles(null, new PipelineOutput(output)));
        workspace.Session.ChooseMember(GroupOf(workspace.Session, KeeperKey).Key, FieldPaths.LoginPassword, BitwardenKey);
        var dialogs = new FakeDialogs { Password = ExportPassword };
        using IApplication app = HeadlessTerminal.Start();
        using var window = new ReviewWindow(workspace, dialogs);
        SessionToken token = app.Begin(window).ShouldNotBeNull();

        // Act
        HeadlessTerminal.Press(app, ReviewKeys.Write.Key);
        app.End(token);

        // Assert
        dialogs.PasswordQuestions.ShouldBe(1);
        dialogs.Errors.ShouldBeEmpty();
        string json = PasswordProtectedExport.Decrypt(File.ReadAllText(output), ExportPassword);
        BitwardenJsonReader.Read(json, "merged.json").Items.ShouldHaveSingleItem().Login.ShouldNotBeNull().Password.ShouldBe(BitwardenPassword);
    }

    [Fact]
    public void Ctrl_w_says_how_many_attachments_to_upload_after_the_import()
    {
        // Arrange
        string output = Path.Combine(DirectoryPath, "merged.json");
        VaultItem keeper = KeeperLogin("rec-1", "Example", "alice", KeeperPassword, "https://example.com", PipelineInputs.KeeperModified) with
        {
            Attachments = [new AttachmentRef("codes.txt", 10, null)],
        };
        var workspace = Workspace(Scan(DirectoryPath, keeper), files: new ReviewFiles(null, new PipelineOutput(output, Plaintext: true)));
        var dialogs = new FakeDialogs();
        using IApplication app = HeadlessTerminal.Start();
        using var window = new ReviewWindow(workspace, dialogs);
        SessionToken token = app.Begin(window).ShouldNotBeNull();

        // Act
        HeadlessTerminal.Press(app, ReviewKeys.Write.Key);
        app.End(token);

        // Assert
        dialogs.Errors.ShouldBeEmpty();
        workspace.Session.Written.ShouldBeTrue();
        window.Message.ShouldContain("1 attachment(s) to upload after the import", StringComparison.Ordinal);
    }

    [Fact]
    public void Ctrl_w_while_a_decision_is_pending_shows_why_and_asks_no_password()
    {
        // Arrange
        string output = Path.Combine(DirectoryPath, "merged.json");
        var workspace = Workspace(ConflictingLogins(DirectoryPath), files: new ReviewFiles(null, new PipelineOutput(output)));
        var dialogs = new FakeDialogs { Password = ExportPassword };
        using IApplication app = HeadlessTerminal.Start();
        using var window = new ReviewWindow(workspace, dialogs);
        SessionToken token = app.Begin(window).ShouldNotBeNull();

        // Act
        HeadlessTerminal.Press(app, ReviewKeys.Write.Key);
        app.End(token);

        // Assert
        dialogs.PasswordQuestions.ShouldBe(0);
        dialogs.Errors.ShouldHaveSingleItem().ShouldContain("1 field(s) and 0 finding(s) still need a decision", StringComparison.Ordinal);
        File.Exists(output).ShouldBeFalse();
    }

    [Fact]
    public void Problems_show_messages_without_values()
    {
        // Arrange
        string output = Path.Combine(DirectoryPath, "merged.json");
        File.WriteAllText(output, "fixture existing output");
        var workspace = Workspace(ConflictingLogins(DirectoryPath), files: new ReviewFiles(null, new PipelineOutput(output, Plaintext: true)));
        workspace.Session.ChooseMember(GroupOf(workspace.Session, KeeperKey).Key, FieldPaths.LoginPassword, BitwardenKey);
        var dialogs = new FakeDialogs();
        using IApplication app = HeadlessTerminal.Start();
        using var window = new ReviewWindow(workspace, dialogs);
        SessionToken token = app.Begin(window).ShouldNotBeNull();

        // Act
        HeadlessTerminal.Press(app, ReviewKeys.Write.Key);
        app.End(token);

        // Assert
        string problem = dialogs.Errors.ShouldHaveSingleItem();
        problem.ShouldContain("already exists", StringComparison.Ordinal);
        problem.ShouldNotContain(KeeperPassword, StringComparison.Ordinal);
        problem.ShouldNotContain(BitwardenPassword, StringComparison.Ordinal);
        File.ReadAllText(output).ShouldBe("fixture existing output");
    }

    [Fact]
    public void F1_lists_every_key()
    {
        // Arrange
        var dialogs = new FakeDialogs();
        using IApplication app = HeadlessTerminal.Start();
        using var window = new ReviewWindow(Workspace(ConflictingLogins(DirectoryPath)), dialogs);
        SessionToken token = app.Begin(window).ShouldNotBeNull();

        // Act
        HeadlessTerminal.Press(app, ReviewKeys.Help.Key);
        app.End(token);

        // Assert
        dialogs.Help.ShouldHaveSingleItem().ShouldBe(ReviewKeys.All);
    }

    [Fact]
    public void Quitting_with_unsaved_decisions_asks_first_and_cancel_keeps_the_review_open()
    {
        // Arrange
        var workspace = Workspace(ConflictingLogins(DirectoryPath));
        workspace.Session.ChooseMember(GroupOf(workspace.Session, KeeperKey).Key, FieldPaths.LoginPassword, KeeperKey);
        var dialogs = new FakeDialogs().AnswerQuit(QuitChoice.Cancel, QuitChoice.Discard);
        using IApplication app = HeadlessTerminal.Start();
        using var window = new ReviewWindow(workspace, dialogs);
        SessionToken token = app.Begin(window).ShouldNotBeNull();

        // Act
        HeadlessTerminal.Press(app, ReviewKeys.Quit.Key);
        app.End(token);
        bool keptOpen = window.IsRunning;
        HeadlessTerminal.Press(app, ReviewKeys.Escape.Key);
        app.End(token);

        // Assert
        keptOpen.ShouldBeTrue();
        dialogs.QuitQuestions.ShouldBe([false, false]);
        window.IsRunning.ShouldBeFalse();
        workspace.Session.IsDirty.ShouldBeTrue();
    }

    [Fact]
    public void Quitting_with_save_writes_the_decisions_file_first()
    {
        // Arrange
        string decisionsPath = Path.Combine(DirectoryPath, "decisions.json");
        var workspace = Workspace(ConflictingLogins(DirectoryPath), files: new ReviewFiles(decisionsPath, null));
        workspace.Session.ChooseMember(GroupOf(workspace.Session, KeeperKey).Key, FieldPaths.LoginPassword, KeeperKey);
        var dialogs = new FakeDialogs().AnswerQuit(QuitChoice.Save);
        using IApplication app = HeadlessTerminal.Start();
        using var window = new ReviewWindow(workspace, dialogs);
        SessionToken token = app.Begin(window).ShouldNotBeNull();

        // Act
        HeadlessTerminal.Press(app, ReviewKeys.Quit.Key);
        app.End(token);

        // Assert
        dialogs.QuitQuestions.ShouldBe([true]);
        window.IsRunning.ShouldBeFalse();
        workspace.Session.IsDirty.ShouldBeFalse();
        File.Exists(decisionsPath).ShouldBeTrue();
    }

    [Fact]
    public void Quitting_without_changes_and_stopping_on_cancellation_ask_nothing()
    {
        // Arrange
        var unchanged = Workspace(ConflictingLogins(DirectoryPath));
        var changed = Workspace(ConflictingLogins(DirectoryPath));
        changed.Session.ChooseMember(GroupOf(changed.Session, KeeperKey).Key, FieldPaths.LoginPassword, KeeperKey);
        var dialogs = new FakeDialogs();
        using IApplication app = HeadlessTerminal.Start();
        using var unchangedWindow = new ReviewWindow(unchanged, dialogs);
        using var changedWindow = new ReviewWindow(changed, dialogs);

        // Act
        SessionToken unchangedToken = app.Begin(unchangedWindow).ShouldNotBeNull();
        HeadlessTerminal.Press(app, ReviewKeys.Escape.Key);
        app.End(unchangedToken);
        SessionToken changedToken = app.Begin(changedWindow).ShouldNotBeNull();
        changedWindow.Stop();
        app.End(changedToken);

        // Assert
        dialogs.QuitQuestions.ShouldBeEmpty();
        unchangedWindow.IsRunning.ShouldBeFalse();
        changedWindow.IsRunning.ShouldBeFalse();
    }
}
