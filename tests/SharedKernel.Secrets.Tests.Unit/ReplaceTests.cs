using System.Runtime.Versioning;

namespace SharedKernel.Secrets.Tests.Unit;

/// <summary>Tests how an encrypted file gets new content.</summary>
[Trait(TestTraitNames.CapabilityName, "SecretReplacement")]
public sealed class ReplaceTests : IDisposable
{
    private const string Existing = VerifiedDocumentScenario.Document;

    private readonly RepositoryScenario _scenario = new();

    [Fact]
    public async Task A_new_file_is_encrypted_once_for_the_same_content()
    {
        // Act
        var first = await _scenario.Replace("content");
        var second = await _scenario.Replace("content");

        // Assert
        first.ShouldBeSuccess().ShouldBe(ReplaceOutcome.Replaced);
        second.ShouldBeSuccess().ShouldBe(ReplaceOutcome.Unchanged);
        _scenario.Sops.Plaintexts.ShouldBe(["content"]);
        var document = await _scenario.Files.Read(RepositoryScenario.New);
        document.IsSuccess.ShouldBeTrue();
    }

    [Fact]
    public async Task A_preview_encrypts_and_writes_nothing()
    {
        // Act
        var outcome = await _scenario.Replace("content", apply: false);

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
        _ = await _scenario.Replace("content");

        // Act
        var preview = await _scenario.Replace("other", apply: false);
        var outcome = await _scenario.Replace("other");

        // Assert
        preview.ShouldBeSuccess().ShouldBe(ReplaceOutcome.Pending);
        outcome.ShouldBeSuccess().ShouldBe(ReplaceOutcome.Replaced);
    }

    [Fact]
    public async Task Compared_content_decides_instead_of_a_time_in_the_plaintext()
    {
        // Arrange
        _ = await _scenario.Replace("content at 1", change: static settings => settings with { ComparedContent = "content"u8.ToArray() });

        // Act
        var outcome = await _scenario.Replace("content at 2", change: static settings => settings with { ComparedContent = "content"u8.ToArray() });

        // Assert
        outcome.ShouldBeSuccess().ShouldBe(ReplaceOutcome.Unchanged);
    }

    [Fact]
    public async Task A_file_without_a_receipt_of_its_bytes_is_encrypted_again()
    {
        // Arrange
        _ = await _scenario.Replace("content", Existing);
        _scenario.Files.Write(Existing, SopsSamples.Json([TestRecipients.First, TestRecipients.Second]));

        // Act
        var outcome = await _scenario.Replace("content", Existing);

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
        var outcome = await _scenario.Replace("content", Existing, apply);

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
        var outcome = await _scenario.Replace("content");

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
        var outcome = await _scenario.Replace("content");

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
        var outcome = await _scenario.Replace("content", file);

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
        var two = await _scenario.Replace("content", apply: false, change: static settings => settings with { ExactRecipients = 2 });
        var three = await _scenario.Replace("content", apply: false, change: static settings => settings with { ExactRecipients = 3 });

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
        var outcome = await _scenario.Replace("content", apply: false, change: settings => settings with { SameAudienceFiles = [related] });

        // Assert
        outcome.IsSuccess.ShouldBe(isAccepted);
    }

    [Fact]
    public async Task A_related_file_with_other_recipients_on_disk_is_refused()
    {
        // Arrange
        _scenario.Files.Write(Existing, SopsSamples.Json([TestRecipients.First]));

        // Act
        var outcome = await _scenario.Replace("content", change: static settings => settings with { SameAudienceFiles = [Existing] });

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
        var outcome = await _scenario.Replace("content", Existing, change: settings => settings with { RulesRoot = trusted.Root });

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
        var outcome = await _scenario.Replace("content", file);

        // Assert
        outcome.ErrorDetails.ShouldNotBeNull().Detail.ShouldContain(expected, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("a/b")]
    [InlineData("..")]
    public async Task A_receipt_name_is_a_file_name(string name)
    {
        // Act
        var outcome = await _scenario.Replace("content", change: settings => settings with { ReceiptName = name });

        // Assert
        outcome.ErrorDetails.ShouldNotBeNull().Detail.ShouldContain("receipt", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_relative_root_is_refused()
    {
        // Arrange
        Func<Task> act = async () => _ = await _scenario.Replace("content", root: "relative");

        // Act, Assert
        await act.ShouldThrow<ArgumentException>();
    }

    [Fact]
    public async Task A_failure_of_sops_holds_no_content()
    {
        // Arrange
        _scenario.Sops.IsFailing = true;

        // Act
        var outcome = await _scenario.Replace("PRIVATE");

        // Assert
        outcome.ErrorDetails.ShouldNotBeNull().Detail.ShouldBe("sops failed.");
    }

    [UnixFact]
    [UnsupportedOSPlatform("windows")]
    public async Task The_receipt_belongs_to_the_owner()
    {
        // Act
        _ = await _scenario.Replace("content");

        // Assert
        File.GetUnixFileMode(_scenario.State).ShouldBe(UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        File.GetUnixFileMode(_scenario.Receipt).ShouldBe(UnixFileMode.UserRead | UnixFileMode.UserWrite);
    }

    /// <inheritdoc />
    public void Dispose() => _scenario.Dispose();
}
