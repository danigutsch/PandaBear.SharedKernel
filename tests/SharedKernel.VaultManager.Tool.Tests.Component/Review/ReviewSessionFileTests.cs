using SharedKernel.SecretScanning;
using SharedKernel.Testing;
using SharedKernel.Vault.Bitwarden;
using SharedKernel.Vault.Matching;
using SharedKernel.Vault.Merge;
using SharedKernel.Vault.Model;
using SharedKernel.Vault.Pipeline;
using SharedKernel.Vault.Import;
using SharedKernel.VaultManager.Tool.Review;
using SharedKernel.VaultManager.Tool.Tests.Component.Pipeline;
using static SharedKernel.VaultManager.Tool.Tests.Component.Review.ReviewVaults;

namespace SharedKernel.VaultManager.Tool.Tests.Component.Review;

/// <summary>Tests that a review workspace saves decisions and writes the merged export to its files.</summary>
public sealed class ReviewSessionFileTests : IDisposable
{
    private const UnixFileMode OwnerOnly = UnixFileMode.UserRead | UnixFileMode.UserWrite;
    private const string NotesPassword = "Gh-notes-Passw0rd!";
    private readonly TemporaryDirectory temporaryDirectory = new();

    private string DirectoryPath => temporaryDirectory.Path;

    /// <inheritdoc />
    public void Dispose() => temporaryDirectory.Dispose();

    [Fact]
    public void Saved_decisions_read_back_as_the_same_decisions_with_pending_entries_for_what_is_left()
    {
        // Arrange
        string decisionsPath = Path.Combine(DirectoryPath, "decisions.json");
        VaultItem github = CodesAndPasswordInNotes("rec-github", PipelineSecrets.GitHubRecoveryCodes(600), NotesPassword);
        VaultItem work = BitwardenLogin("bw-github", "GitHub", "bob", BitwardenPassword, "https://github.com", PipelineInputs.BitwardenRevision);
        var scanned = Scan(
            DirectoryPath,
            KeeperLogin("rec-1", "Example", "alice", KeeperPassword, "https://example.com"),
            BitwardenLogin("bw-1", "Example", "alice", BitwardenPassword, "https://example.com"),
            github,
            work);
        var workspace = Workspace(scanned, files: new ReviewFiles(decisionsPath, null));
        string groupKey = GroupOf(workspace.Session, KeeperKey).Key;
        workspace.Session.ChooseMember(groupKey, FieldPaths.LoginPassword, BitwardenKey);
        string codesId = workspace.Session.Findings(GroupOf(workspace.Session, OriginKey(github)).Key).ShouldHaveSingleItem(finding => finding.Kind == SecretKind.RecoveryCodes).FindingId;
        workspace.Session.DecideFinding(OriginKey(github), codesId, FindingDecision.Rejected);
        workspace.Session.Link(OriginKey(github), OriginKey(work));

        // Act
        workspace.Save();
        var saved = DecisionsFile.Read(decisionsPath);
        var reopened = Workspace(scanned, saved, new ReviewFiles(decisionsPath, null));

        // Assert
        workspace.Session.IsDirty.ShouldBeFalse();
        saved.Find(groupKey, FieldPaths.LoginPassword).ShouldBe(FieldChoice.Member(FieldPaths.LoginPassword, BitwardenKey));
        saved.FindFinding(OriginKey(github), codesId).ShouldBe(FindingDecision.Rejected);
        saved.Overrides.Links.ShouldBe([new OriginKeyPair(OriginKey(github), OriginKey(work))]);
        var githubDecisions = saved.Findings.ShouldHaveSingleItem();
        githubDecisions.ItemName.ShouldBe("GitHub");
        githubDecisions.Choices.ShouldHaveSingleItem(choice => choice.Decision == FindingDecision.Pending).FindingId.ShouldNotBe(codesId);
        DecisionsFile.Serialize(reopened.Session.Decisions).ShouldBe(DecisionsFile.Serialize(workspace.Session.Decisions));
        reopened.Session.Pending.Fields.ShouldBeEmpty();
        reopened.Session.Pending.FindingCount.ShouldBe(1);
        reopened.Session.IsDirty.ShouldBeFalse();
    }

    [Fact]
    public void Saved_decisions_file_is_readable_only_by_its_owner_and_holds_no_values()
    {
        // Arrange
        string decisionsPath = Path.Combine(DirectoryPath, "decisions.json");
        string[] codes = PipelineSecrets.GitHubRecoveryCodes(610);
        var workspace = Workspace(
            Scan(DirectoryPath, KeeperLogin("rec-1", "Example", "alice", KeeperPassword, "https://example.com"), BitwardenLogin("bw-1", "Example", "alice", BitwardenPassword, "https://example.com"), CodesAndPasswordInNotes("rec-github", codes, NotesPassword)),
            files: new ReviewFiles(decisionsPath, null));
        workspace.Session.ChooseMember(GroupOf(workspace.Session, KeeperKey).Key, FieldPaths.LoginPassword, KeeperKey);

        // Act
        workspace.Save();

        // Assert
        string text = File.ReadAllText(decisionsPath);
        string[] secrets = [KeeperPassword, BitwardenPassword, NotesPassword, .. codes];
        secrets.ShouldAllSatisfy(secret => text.ShouldNotContain(secret, StringComparison.Ordinal));
        if (!OperatingSystem.IsWindows())
        {
            File.GetUnixFileMode(decisionsPath).ShouldBe(OwnerOnly);
        }
    }

    [Fact]
    public void Saving_without_a_decisions_file_is_refused()
    {
        // Arrange
        var workspace = Workspace(ConflictingLogins(DirectoryPath));
        workspace.Session.ChooseMember(GroupOf(workspace.Session, KeeperKey).Key, FieldPaths.LoginPassword, KeeperKey);
        var action = () => workspace.Save();

        // Act
        var exception = action.ShouldThrow<InvalidOperationException>();

        // Assert
        exception.Message.ShouldContain("--decisions", StringComparison.Ordinal);
        workspace.Session.IsDirty.ShouldBeTrue();
    }

    [Fact]
    public void Nothing_is_written_while_a_field_needs_a_decision()
    {
        // Arrange
        string output = Path.Combine(DirectoryPath, "merged.json");
        var workspace = Workspace(ConflictingLogins(DirectoryPath), files: new ReviewFiles(null, new PipelineOutput(output)));
        var action = () => workspace.Write(ExportPassword);

        // Act
        var exception = action.ShouldThrow<InvalidOperationException>();

        // Assert
        exception.Message.ShouldContain("1 field(s) and 0 finding(s)", StringComparison.Ordinal);
        File.Exists(output).ShouldBeFalse();
    }

    [Fact]
    public void Nothing_is_written_while_a_proposed_finding_needs_a_decision()
    {
        // Arrange
        string output = Path.Combine(DirectoryPath, "merged.json");
        var workspace = Workspace(Scan(DirectoryPath, CodesAndPasswordInNotes("rec-github", PipelineSecrets.GitHubRecoveryCodes(620), NotesPassword)), files: new ReviewFiles(null, new PipelineOutput(output)));
        var action = () => workspace.Write(ExportPassword);

        // Act
        var exception = action.ShouldThrow<InvalidOperationException>();

        // Assert
        exception.Message.ShouldContain("0 field(s) and 1 finding(s)", StringComparison.Ordinal);
        File.Exists(output).ShouldBeFalse();
    }

    [Fact]
    public void Written_export_decrypts_with_the_entered_password_and_is_readable_only_by_its_owner()
    {
        // Arrange
        string output = Path.Combine(DirectoryPath, "merged.json");
        var workspace = Workspace(ConflictingLogins(DirectoryPath), files: new ReviewFiles(null, new PipelineOutput(output)));
        workspace.Session.ChooseMember(GroupOf(workspace.Session, KeeperKey).Key, FieldPaths.LoginPassword, BitwardenKey);

        // Act
        workspace.Write(ExportPassword);

        // Assert
        string json = PasswordProtectedExport.Decrypt(File.ReadAllText(output), ExportPassword);
        var item = BitwardenJsonReader.Read(json, "merged.json").Items.ShouldHaveSingleItem();
        item.Login.ShouldNotBeNull().Password.ShouldBe(BitwardenPassword);
        item.PasswordHistory.ShouldHaveSingleItem().Password.ShouldBe(KeeperPassword);
        if (!OperatingSystem.IsWindows())
        {
            File.GetUnixFileMode(output).ShouldBe(OwnerOnly);
        }
    }

    [Fact]
    public void Plaintext_output_is_written_as_unencrypted_JSON_without_a_password()
    {
        // Arrange
        string output = Path.Combine(DirectoryPath, "merged.json");
        var workspace = Workspace(ConflictingLogins(DirectoryPath), files: new ReviewFiles(null, new PipelineOutput(output, Plaintext: true)));
        workspace.Session.ChooseMember(GroupOf(workspace.Session, KeeperKey).Key, FieldPaths.LoginPassword, KeeperKey);

        // Act
        workspace.Write(null);

        // Assert
        FormatDetector.Detect(output).ShouldBe(VaultFileFormat.BitwardenJson);
        BitwardenJsonReader.Read(File.ReadAllText(output), "merged.json").Items.ShouldHaveSingleItem().Login.ShouldNotBeNull().Password.ShouldBe(KeeperPassword);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("short-pass")]
    public void Encrypted_output_needs_a_long_enough_password(string? password)
    {
        // Arrange
        string output = Path.Combine(DirectoryPath, "merged.json");
        var workspace = Workspace(ConflictingLogins(DirectoryPath), files: new ReviewFiles(null, new PipelineOutput(output)));
        workspace.Session.ChooseMember(GroupOf(workspace.Session, KeeperKey).Key, FieldPaths.LoginPassword, KeeperKey);
        var action = () => workspace.Write(password);

        // Act
        var exception = action.ShouldThrow<ArgumentException>();

        // Assert
        exception.Message.ShouldContain("at least 12 characters", StringComparison.Ordinal);
        File.Exists(output).ShouldBeFalse();
    }

    [Fact]
    public void Existing_output_is_kept_without_force_and_replaced_with_force()
    {
        // Arrange
        string output = Path.Combine(DirectoryPath, "merged.json");
        File.WriteAllText(output, "fixture existing output");
        var kept = Workspace(ConflictingLogins(DirectoryPath), files: new ReviewFiles(null, new PipelineOutput(output, Plaintext: true)));
        kept.Session.ChooseMember(GroupOf(kept.Session, KeeperKey).Key, FieldPaths.LoginPassword, KeeperKey);
        var replaced = Workspace(ConflictingLogins(DirectoryPath), files: new ReviewFiles(null, new PipelineOutput(output, Plaintext: true, Force: true)));
        replaced.Session.ChooseMember(GroupOf(replaced.Session, KeeperKey).Key, FieldPaths.LoginPassword, KeeperKey);
        var refused = () => kept.Write(null);

        // Act
        var exception = refused.ShouldThrow<IOException>();
        string afterRefusal = File.ReadAllText(output);
        replaced.Write(null);

        // Assert
        exception.Message.ShouldContain("already exists", StringComparison.Ordinal);
        afterRefusal.ShouldBe("fixture existing output");
        FormatDetector.Detect(output).ShouldBe(VaultFileFormat.BitwardenJson);
    }

    [Fact]
    public void Output_that_is_an_input_is_never_written()
    {
        // Arrange
        var scanned = ConflictingLogins(DirectoryPath);
        string input = scanned.InputPaths[0];
        File.WriteAllText(input, "fixture input");
        var workspace = Workspace(scanned, files: new ReviewFiles(null, new PipelineOutput(input, Plaintext: true, Force: true)));
        workspace.Session.ChooseMember(GroupOf(workspace.Session, KeeperKey).Key, FieldPaths.LoginPassword, KeeperKey);
        var action = () => workspace.Write(null);

        // Act
        var exception = action.ShouldThrow<IOException>();

        // Assert
        exception.Message.ShouldContain("is also an input file", StringComparison.Ordinal);
        File.ReadAllText(input).ShouldBe("fixture input");
    }

    [Fact]
    public void Writing_without_an_output_file_is_refused()
    {
        // Arrange
        var workspace = Workspace(ConflictingLogins(DirectoryPath));
        workspace.Session.ChooseMember(GroupOf(workspace.Session, KeeperKey).Key, FieldPaths.LoginPassword, KeeperKey);
        var action = () => workspace.Write(ExportPassword);

        // Act
        var exception = action.ShouldThrow<InvalidOperationException>();

        // Assert
        exception.Message.ShouldContain("--output", StringComparison.Ordinal);
        Directory.GetFiles(DirectoryPath).ShouldBeEmpty();
    }
}
