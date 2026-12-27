using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Text;
using SharedKernel.IO;

namespace SharedKernel.Secrets.Tests.Unit;

/// <summary>Tests how an encrypted file gets new content.</summary>
[Trait(TestTraitNames.CapabilityName, "SecretReplacement")]
public sealed class ReplaceTests : IDisposable
{
    private const string Existing = VerifiedDocumentScenario.Document;
    private const string Content = """{"name":"content"}""";
    private const string Other = """{"name":"other"}""";
    private const UnixFileMode OwnerDirectory = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;

    private readonly RepositoryScenario _scenario = new();

    [Fact]
    public async Task A_new_file_is_encrypted_once_for_the_same_content()
    {
        // Act
        var first = await _scenario.Replace(Content);
        var second = await _scenario.Replace(Content);

        // Assert
        first.ShouldBeSuccess().ShouldBe(ReplaceOutcome.Replaced);
        second.ShouldBeSuccess().ShouldBe(ReplaceOutcome.Unchanged);
        _scenario.Sops.Plaintexts.ShouldBe([Content]);
        var document = await _scenario.Files.Read(RepositoryScenario.New);
        document.IsSuccess.ShouldBeTrue();
    }

    [Fact]
    public async Task A_preview_encrypts_and_writes_nothing()
    {
        // Act
        var outcome = await _scenario.Replace(Content, apply: false);

        // Assert
        outcome.ShouldBeSuccess().ShouldBe(ReplaceOutcome.Pending);
        _scenario.Sops.Plaintexts.ShouldBeEmpty();
        _scenario.Files.PathOf(RepositoryScenario.New).ShouldNotExistAsFile();
        _scenario.State.ShouldNotExistAsDirectory();
    }

    [Fact]
    public async Task Other_content_replaces_the_file()
    {
        // Arrange
        _ = await _scenario.Replace(Content);

        // Act
        var preview = await _scenario.Replace(Other, apply: false);
        var outcome = await _scenario.Replace(Other);

        // Assert
        preview.ShouldBeSuccess().ShouldBe(ReplaceOutcome.Pending);
        outcome.ShouldBeSuccess().ShouldBe(ReplaceOutcome.Replaced);
    }

    [Fact]
    public async Task Compared_content_decides_instead_of_a_time_in_the_plaintext()
    {
        // Arrange
        _ = await _scenario.Replace("[1]", change: static settings => settings with { ComparedContent = "content"u8.ToArray() });

        // Act
        var outcome = await _scenario.Replace("[2]", change: static settings => settings with { ComparedContent = "content"u8.ToArray() });

        // Assert
        outcome.ShouldBeSuccess().ShouldBe(ReplaceOutcome.Unchanged);
    }

    [Fact]
    public async Task A_file_without_a_receipt_of_its_bytes_is_encrypted_again()
    {
        // Arrange
        _ = await _scenario.Replace(Content, Existing);
        _scenario.Files.Write(Existing, SopsSamples.Json([TestRecipients.First, TestRecipients.Second]));

        // Act
        var outcome = await _scenario.Replace(Content, Existing);

        // Assert
        outcome.ShouldBeSuccess().ShouldBe(ReplaceOutcome.Replaced);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_file_with_other_recipients_is_not_replaced(bool apply)
    {
        // Arrange
        var content = SopsSamples.Json([TestRecipients.First]);
        _scenario.Files.Write(Existing, content);

        // Act
        var outcome = await _scenario.Replace(Content, Existing, apply);

        // Assert
        outcome.ErrorDetails.ShouldNotBeNull().Detail.ShouldContain("correct its recipients first", StringComparison.Ordinal);
        var kept = await File.ReadAllTextAsync(_scenario.Files.PathOf(Existing), TestContext.Current.CancellationToken);
        kept.ShouldBe(content);
        _scenario.Sops.Plaintexts.ShouldBeEmpty();
    }

    [Fact]
    public async Task Output_with_other_recipients_is_not_written()
    {
        // Arrange
        _scenario.Sops.OtherRecipients = [TestRecipients.First];

        // Act
        var outcome = await _scenario.Replace(Content);

        // Assert
        outcome.ErrorDetails.ShouldNotBeNull().Detail.ShouldContain("nothing was written", StringComparison.Ordinal);
        _scenario.Files.PathOf(RepositoryScenario.New).ShouldNotExistAsFile();
    }

    [Fact]
    public async Task Rules_that_change_during_the_encryption_stop_the_write()
    {
        // Arrange
        using var other = VerifiedDocumentScenario.WithAddedRecipient();
        var rules = await File.ReadAllTextAsync(other.PathOf(SecretsConfigurationFile.RelativePath), TestContext.Current.CancellationToken);
        _scenario.Sops.Meanwhile = () => _scenario.Files.Write(SecretsConfigurationFile.RelativePath, rules);

        // Act
        var outcome = await _scenario.Replace(Content);

        // Assert
        outcome.IsFailure.ShouldBeTrue();
        _scenario.Files.PathOf(RepositoryScenario.New).ShouldNotExistAsFile();
    }

    [Theory]
    [InlineData(Existing)]
    [InlineData(RepositoryScenario.New)]
    public async Task A_concurrent_change_is_kept(string file)
    {
        // Arrange
        var change = SopsSamples.Json([TestRecipients.First, TestRecipients.Second]) + "\n\n\n";
        _scenario.Sops.Meanwhile = () => _scenario.Files.Write(file, change);

        // Act
        var outcome = await _scenario.Replace(Content, file);

        // Assert
        outcome.IsFailure.ShouldBeTrue();
        var kept = await File.ReadAllTextAsync(_scenario.Files.PathOf(file), TestContext.Current.CancellationToken);
        kept.ShouldBe(change);
        _scenario.Receipt.ShouldNotExistAsFile();
    }

    [Fact]
    public async Task A_required_number_of_recipients_is_checked()
    {
        // Act
        var two = await _scenario.Replace(Content, apply: false, change: static settings => settings with { ExactRecipients = 2 });
        var three = await _scenario.Replace(Content, apply: false, change: static settings => settings with { ExactRecipients = 3 });

        // Assert
        two.IsSuccess.ShouldBeTrue();
        three.ErrorDetails.ShouldNotBeNull().Detail.ShouldContain("required number of recipients", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(Existing, true)]
    [InlineData("secrets/missing.sops.json", true)]
    [InlineData("other/unruled.sops.json", false)]
    [InlineData("secrets/not-encrypted.json", false)]
    public async Task Related_files_need_the_same_recipients(string related, bool isAccepted)
    {
        // Act
        var outcome = await _scenario.Replace(Content, apply: false, change: settings => settings with { SameAudienceFiles = [related] });

        // Assert
        outcome.IsSuccess.ShouldBe(isAccepted);
    }

    [Fact]
    public async Task A_related_file_with_other_recipients_on_disk_is_refused()
    {
        // Arrange
        _scenario.Files.Write(Existing, SopsSamples.Json([TestRecipients.First]));

        // Act
        var outcome = await _scenario.Replace(Content, change: static settings => settings with { SameAudienceFiles = [Existing] });

        // Assert
        outcome.IsFailure.ShouldBeTrue();
        _scenario.Sops.Plaintexts.ShouldBeEmpty();
    }

    [Fact]
    public async Task Rules_of_another_root_decide()
    {
        // Arrange
        using var trusted = VerifiedDocumentScenario.WithAddedRecipient();

        // Act
        var outcome = await _scenario.Replace(Content, Existing, change: settings => settings with { RulesRoot = trusted.Root });

        // Assert
        outcome.ErrorDetails.ShouldNotBeNull().Detail.ShouldContain(TestRecipients.Third, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("other/export.sops.json", "No creation rule")]
    [InlineData("../export.sops.json", "")]
    [InlineData("secrets/export.sops.env", "Only YAML and JSON")]
    public async Task A_file_without_a_rule_is_refused(string file, string expected)
    {
        // Act
        var outcome = await _scenario.Replace(Content, file);

        // Assert
        outcome.ErrorDetails.ShouldNotBeNull().Detail.ShouldContain(expected, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("a/b")]
    [InlineData("..")]
    public async Task A_receipt_name_is_a_file_name(string name)
    {
        // Act
        var outcome = await _scenario.Replace(Content, change: settings => settings with { ReceiptName = name });

        // Assert
        outcome.ErrorDetails.ShouldNotBeNull().Detail.ShouldContain("receipt", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_relative_root_is_refused()
    {
        // Arrange
        Func<Task> act = async () => _ = await _scenario.Replace(Content, root: "relative");

        // Act, Assert
        await act.ShouldThrow<ArgumentException>();
    }

    [Fact]
    public async Task A_failure_of_sops_holds_no_content()
    {
        // Arrange
        _scenario.Sops.IsFailing = true;
        _scenario.Sops.Failure = "sops exited with code 203: Error unmarshalling input json: invalid character near PRIVATE";

        // Act
        var outcome = await _scenario.Replace("[\"PRIVATE\"]");

        // Assert
        outcome.ErrorDetails.ShouldNotBeNull().Detail.ShouldBe("sops could not encrypt the content (exit code 203); nothing was written.");
    }

    [UnixFact]
    [UnsupportedOSPlatform("windows")]
    public async Task The_receipt_belongs_to_the_owner()
    {
        // Act
        _ = await _scenario.Replace(Content);

        // Assert
        File.GetUnixFileMode(_scenario.State).ShouldBe(UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        File.GetUnixFileMode(_scenario.Receipt).ShouldBe(UnixFileMode.UserRead | UnixFileMode.UserWrite);
    }

    [Fact]
    public async Task A_receipt_cannot_confirm_a_guess_of_the_content_without_the_key()
    {
        // Arrange
        _ = await _scenario.Replace(Content);
        var token = TestContext.Current.CancellationToken;
        var ciphertext = await File.ReadAllBytesAsync(_scenario.Files.PathOf(RepositoryScenario.New), token);
        byte[] bound = [.. SHA256.HashData(Encoding.UTF8.GetBytes(Content)), .. SHA256.HashData(ciphertext)];

        // Act
        var receipt = await File.ReadAllTextAsync(_scenario.Receipt, token);
        var key = await File.ReadAllBytesAsync(_scenario.Key, token);

        // Assert
        receipt.ShouldNotBe(Convert.ToHexStringLower(SHA256.HashData(bound)));
        receipt.ShouldBe(Convert.ToHexStringLower(HMACSHA256.HashData(key, bound)));
        key.Length.ShouldBe(32);
    }

    [UnixFact]
    [UnsupportedOSPlatform("windows")]
    public async Task A_receipt_of_another_key_counts_as_none()
    {
        // Arrange
        _ = await _scenario.Replace(Content);
        await File.WriteAllBytesAsync(_scenario.Key, RandomNumberGenerator.GetBytes(32), TestContext.Current.CancellationToken);

        // Act
        var outcome = await _scenario.Replace(Content, apply: false);

        // Assert
        outcome.ShouldBeSuccess().ShouldBe(ReplaceOutcome.Pending);
        File.GetUnixFileMode(_scenario.Key).ShouldBe(UnixFileMode.UserRead | UnixFileMode.UserWrite);
    }

    [UnixFact]
    [UnsupportedOSPlatform("windows")]
    public async Task One_key_serves_every_receipt()
    {
        // Arrange
        _ = await _scenario.Replace(Content);
        var token = TestContext.Current.CancellationToken;
        var first = await File.ReadAllBytesAsync(_scenario.Key, token);

        // Act
        _ = await _scenario.Replace(Other, Existing, change: static settings => settings with { ReceiptName = "other.receipt" });

        // Assert
        var second = await File.ReadAllBytesAsync(_scenario.Key, token);
        second.ShouldBe(first);
    }

    [UnixTheory]
    [InlineData(UnixFileMode.GroupRead)]
    [InlineData(UnixFileMode.OtherRead)]
    [UnsupportedOSPlatform("windows")]
    public async Task A_key_that_others_can_read_is_refused(UnixFileMode extra)
    {
        // Arrange
        _ = await _scenario.Replace(Content);
        File.SetUnixFileMode(_scenario.Key, UnixFileMode.UserRead | UnixFileMode.UserWrite | extra);

        // Act
        var outcome = await _scenario.Replace(Content, apply: false);

        // Assert
        outcome.ErrorDetails.ShouldNotBeNull().Detail.ShouldContain(".receipt-key", StringComparison.Ordinal);
    }

    [UnixTheory]
    [InlineData(UnixFileMode.GroupExecute)]
    [InlineData(UnixFileMode.OtherRead)]
    [UnsupportedOSPlatform("windows")]
    public async Task A_state_directory_that_others_can_use_is_refused(UnixFileMode extra)
    {
        // Arrange
        Directory.CreateDirectory(_scenario.State);
        File.SetUnixFileMode(_scenario.State, OwnerDirectory | extra);

        // Act
        var outcome = await _scenario.Replace(Content, apply: false);

        // Assert
        outcome.ErrorDetails.ShouldNotBeNull().Detail.ShouldContain("state directory", StringComparison.Ordinal);
    }

    [UnixFact]
    public async Task A_state_directory_of_another_account_is_refused()
    {
        // Act
        var outcome = await _scenario.Replace(Content, apply: false, change: static settings => settings with { StateDirectory = "/usr" });

        // Assert
        outcome.ErrorDetails.ShouldNotBeNull().Detail.ShouldContain("state directory", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("")]
    [InlineData("state")]
    [InlineData("missing/state")]
    public async Task A_state_directory_below_the_secrets_root_is_refused(string relative)
    {
        // Act
        var outcome = await _scenario.Replace(Content, change: settings => settings with { StateDirectory = Path.Join(_scenario.Files.Root, relative) });

        // Assert
        outcome.ErrorDetails.ShouldNotBeNull().Detail.ShouldContain("outside", StringComparison.Ordinal);
        _scenario.Sops.Plaintexts.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_state_directory_below_the_rules_root_is_refused()
    {
        // Arrange
        using var trusted = VerifiedDocumentScenario.Exact();

        // Act
        var outcome = await _scenario.Replace(Content, change: settings => settings with { RulesRoot = trusted.Root, StateDirectory = trusted.PathOf("state") });

        // Assert
        outcome.ErrorDetails.ShouldNotBeNull().Detail.ShouldContain("outside", StringComparison.Ordinal);
    }

    [SymbolicLinkFact]
    public async Task A_state_directory_that_a_link_leads_below_the_root_is_refused()
    {
        // Arrange
        Directory.CreateSymbolicLink(_scenario.State, Directory.CreateDirectory(_scenario.Files.PathOf("state")).FullName);

        // Act
        var outcome = await _scenario.Replace(Content);

        // Assert
        outcome.ErrorDetails.ShouldNotBeNull().Detail.ShouldContain("outside", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("""{"password_unencrypted":"PRIVATE"}""")]
    [InlineData("""{"a":[{"b":{"password_unencrypted":"PRIVATE"}}]}""")]
    [InlineData("""{"password\u005funencrypted":"PRIVATE"}""")]
    public async Task Content_that_sops_would_leave_in_clear_is_refused(string content)
    {
        // Act
        var preview = await _scenario.Replace(content, apply: false);
        var outcome = await _scenario.Replace(content);

        // Assert
        preview.IsFailure.ShouldBeTrue();
        outcome.ErrorDetails.ShouldNotBeNull().Detail.ShouldContain("_unencrypted", StringComparison.Ordinal);
        outcome.ErrorDetails.ShouldNotBeNull().Detail.ShouldNotContain("PRIVATE", StringComparison.Ordinal);
        _scenario.Sops.Plaintexts.ShouldBeEmpty();
    }

    [Fact]
    public async Task YAML_content_that_sops_would_leave_in_clear_is_refused()
    {
        // Act
        var outcome = await _scenario.Replace("a:\n  password_unencrypted: PRIVATE\n", "secrets/export.sops.yaml");

        // Assert
        outcome.ErrorDetails.ShouldNotBeNull().Detail.ShouldContain("_unencrypted", StringComparison.Ordinal);
        _scenario.Sops.Plaintexts.ShouldBeEmpty();
    }

    [Fact]
    public async Task An_encrypted_document_with_a_name_that_sops_leaves_in_clear_is_not_written()
    {
        // Arrange
        _scenario.Sops.Output = "a:\n    x_unencrypted: PRIVATE\n";

        // Act
        var outcome = await _scenario.Replace("a: b\n", "secrets/export.sops.yaml");

        // Assert
        outcome.ErrorDetails.ShouldNotBeNull().Detail.ShouldContain("_unencrypted", StringComparison.Ordinal);
        outcome.ErrorDetails.ShouldNotBeNull().Detail.ShouldNotContain("PRIVATE", StringComparison.Ordinal);
        _scenario.Files.PathOf("secrets/export.sops.yaml").ShouldNotExistAsFile();
    }

    [Theory]
    [InlineData("")]
    [InlineData("rel")]
    public async Task A_rules_root_that_is_not_absolute_is_refused(string rulesRoot)
    {
        // Act
        var outcome = await _scenario.Replace(Content, change: settings => settings with { RulesRoot = rulesRoot });

        // Assert
        outcome.ErrorDetails.ShouldNotBeNull().Detail.ShouldContain("absolute path", StringComparison.Ordinal);
        _scenario.Sops.Plaintexts.ShouldBeEmpty();
    }

    [UnixFact]
    [UnsupportedOSPlatform("windows")]
    public async Task A_key_that_a_crashed_run_left_with_two_names_is_usable_again()
    {
        // Arrange
        _ = await _scenario.Replace(Content);
        var leftover = LeftoverKey.Link(_scenario.State, TimeSpan.FromMinutes(2));

        // Act
        var outcome = await _scenario.Replace(Content);

        // Assert
        outcome.ShouldBeSuccess().ShouldBe(ReplaceOutcome.Unchanged);
        leftover.ShouldNotExistAsFile();
    }

    [UnixFact]
    [UnsupportedOSPlatform("windows")]
    public async Task A_preview_leaves_a_temporary_key_in_place()
    {
        // Arrange
        _ = await _scenario.Replace(Content);
        var leftover = LeftoverKey.Link(_scenario.State, TimeSpan.FromMinutes(2));

        // Act
        _ = await _scenario.Replace(Content, apply: false);

        // Assert
        leftover.ShouldExistAsFile();
    }

    [Theory]
    [InlineData(UnixFileType.RegularFile, true, true)]
    [InlineData(UnixFileType.RegularFile, false, false)]
    [InlineData(UnixFileType.SymbolicLink, true, false)]
    public void Only_a_temporary_key_of_the_account_is_removed(UnixFileType type, bool isOwned, bool expected)
    {
        // Act
        var isRemovable = LeftoverKeys.IsRemovable(type, isOwned);

        // Assert
        isRemovable.ShouldBe(expected);
    }

    [UnixFact]
    [UnsupportedOSPlatform("windows")]
    public async Task A_temporary_key_of_a_run_that_can_still_be_going_on_stays()
    {
        // Arrange
        _ = await _scenario.Replace(Content);
        var leftover = LeftoverKey.Link(_scenario.State, TimeSpan.Zero);

        // Act
        var outcome = await _scenario.Replace(Content);

        // Assert
        outcome.IsFailure.ShouldBeTrue();
        leftover.ShouldExistAsFile();
    }

    [Fact]
    public async Task A_name_that_only_contains_the_suffix_is_encrypted()
    {
        // Act
        var outcome = await _scenario.Replace("""{"password_unencrypted_no":"_unencrypted"}""");

        // Assert
        outcome.ShouldBeSuccess().ShouldBe(ReplaceOutcome.Replaced);
    }

    [Fact]
    public async Task JSON_content_that_cannot_be_checked_is_refused()
    {
        // Act
        var outcome = await _scenario.Replace("PRIVATE");

        // Assert
        outcome.ErrorDetails.ShouldNotBeNull().Detail.ShouldBe("The content is not valid JSON.");
    }

    [UnixFact]
    [UnsupportedOSPlatform("windows")]
    public async Task A_new_file_belongs_to_the_owner_and_leaves_no_temporary_file()
    {
        // Act
        _ = await _scenario.Replace(Content);

        // Assert
        var file = _scenario.Files.PathOf(RepositoryScenario.New);
        File.GetUnixFileMode(file).ShouldBe(UnixFileMode.UserRead | UnixFileMode.UserWrite);
        Directory.GetFileSystemEntries(Path.GetDirectoryName(file)!).ShouldBe([file]);
    }

    [SymbolicLinkFact]
    public async Task A_directory_that_becomes_a_link_during_the_encryption_is_not_followed()
    {
        // Arrange
        using var elsewhere = new TemporaryDirectory();
        _scenario.Sops.Meanwhile = () => Directory.CreateSymbolicLink(_scenario.Files.PathOf("secrets/new"), elsewhere.Path);

        // Act
        var outcome = await _scenario.Replace(Content);

        // Assert
        outcome.IsFailure.ShouldBeTrue();
        Directory.GetFileSystemEntries(elsewhere.Path).ShouldBeEmpty();
    }

    /// <inheritdoc />
    public void Dispose() => _scenario.Dispose();
}
