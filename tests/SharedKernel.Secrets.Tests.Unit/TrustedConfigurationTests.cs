using System.Runtime.Versioning;

namespace SharedKernel.Secrets.Tests.Unit;

/// <summary>Tests that <see cref="SecretsConfigurationFile.ReadTrusted"/> and <see cref="VerifiedSopsDocument.ReadTrusted"/> refuse a file that another account can change.</summary>
[Trait(TestTraitNames.CapabilityName, "Secrets")]
[SupportedOSPlatform("linux")]
public sealed class TrustedConfigurationTests
{
    [LinuxFact]
    public async Task Rules_that_only_the_account_can_change_are_read()
    {
        // Arrange
        using var repository = VerifiedDocumentScenario.OnlyForOwner();

        // Act
        var rules = await SecretsConfigurationFile.ReadTrusted(repository.Root, TestContext.Current.CancellationToken);

        // Assert
        rules.FirstMatch(TestRecipients.File(VerifiedDocumentScenario.Document)).ShouldNotBeNull();
    }

    [LinuxTheory]
    [InlineData(SecretsConfigurationFile.RelativePath, SecretsConfigurationFile.RelativePath)]
    [InlineData(".config", ".config")]
    [InlineData("", "the root of the repository")]
    public async Task Rules_that_another_account_can_change_are_refused(string path, string name)
    {
        // Arrange
        using var repository = VerifiedDocumentScenario.OnlyForOwner();
        File.SetUnixFileMode(repository.PathOf(path), VerifiedDocumentScenario.OwnerOnly | UnixFileMode.OtherWrite);
        Func<Task> read = async () => _ = await SecretsConfigurationFile.ReadTrusted(repository.Root, TestContext.Current.CancellationToken);

        // Act
        var exception = await read.ShouldThrow<InvalidOperationException>();

        // Assert
        exception.Message.ShouldBe(
            $"{SecretsConfigurationFile.RelativePath}: {SecretsConfigurationFile.RelativePath} decides who can read a secret, so {name} must belong to the "
            + "running account or root, and neither its group nor others may write to it.");
    }

    [LinuxFact]
    public async Task Rules_that_are_missing_or_not_valid_are_refused()
    {
        // Arrange
        using var repository = VerifiedDocumentScenario.OnlyForOwner();
        Func<Task> read = async () => _ = await SecretsConfigurationFile.ReadTrusted(repository.Root, TestContext.Current.CancellationToken);
        await File.WriteAllTextAsync(repository.PathOf(SecretsConfigurationFile.RelativePath), """{ "version": 2, "creationRules": [] }""", TestContext.Current.CancellationToken);

        // Act
        var invalid = await read.ShouldThrow<InvalidOperationException>();
        File.Delete(repository.PathOf(SecretsConfigurationFile.RelativePath));
        var missing = await read.ShouldThrow<InvalidOperationException>();

        // Assert
        invalid.Message.ShouldBe($"{SecretsConfigurationFile.RelativePath}: $.version must be 1.");
        missing.Message.ShouldBe($"{SecretsConfigurationFile.RelativePath} does not exist.");
    }

    [LinuxFact]
    public async Task A_document_that_only_the_account_can_change_is_read()
    {
        // Arrange
        using var repository = VerifiedDocumentScenario.OnlyForOwner();
        var expected = await File.ReadAllBytesAsync(repository.PathOf(VerifiedDocumentScenario.Document), TestContext.Current.CancellationToken);

        // Act
        var result = await repository.ReadTrusted();

        // Assert
        result.ShouldBeSuccess().Ciphertext.ToArray().ShouldBe(expected);
    }

    [LinuxTheory]
    [InlineData(VerifiedDocumentScenario.Document, VerifiedDocumentScenario.Document)]
    [InlineData("secrets", "secrets")]
    [InlineData("", "the root of the repository")]
    public async Task A_document_that_another_account_can_change_is_refused(string path, string name)
    {
        // Arrange
        using var repository = VerifiedDocumentScenario.OnlyForOwner();
        File.SetUnixFileMode(repository.PathOf(path), VerifiedDocumentScenario.OwnerOnly | UnixFileMode.OtherWrite);

        // Act
        var result = await repository.ReadTrusted();

        // Assert
        result.ErrorDetails.ShouldNotBeNull().Detail.ShouldContain(
            $"so {name} must belong to the running account or root, and neither its group nor others may write to it.", StringComparison.Ordinal);
    }

    [LinuxTheory]
    [InlineData("link", "Symbolic links are not")]
    [InlineData("missing", "does not exist in this spelling")]
    [InlineData("empty", "nonempty")]
    [InlineData("large", "larger than 10 bytes")]
    public async Task A_document_that_is_no_usable_file_is_refused(string kind, string problem)
    {
        // Arrange
        using var repository = VerifiedDocumentScenario.OnlyForOwner();
        repository.Break(kind);

        // Act
        var result = await repository.ReadTrusted(maxBytes: kind == "large" ? 10 : VerifiedSopsDocument.MaxBytes);

        // Assert
        result.ErrorDetails.ShouldNotBeNull().Detail.ShouldContain(problem, StringComparison.Ordinal);
    }
}
