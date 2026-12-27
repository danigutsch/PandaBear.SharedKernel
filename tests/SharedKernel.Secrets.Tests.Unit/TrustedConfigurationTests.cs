using System.Runtime.Versioning;

namespace SharedKernel.Secrets.Tests.Unit;

/// <summary>Tests that <see cref="SecretsConfigurationFile.ReadTrusted"/> refuses rules that another account can change.</summary>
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
        File.SetUnixFileMode(repository.PathOf(path), VerifiedDocumentScenario.OwnerOnly | UnixFileMode.GroupWrite);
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
}
