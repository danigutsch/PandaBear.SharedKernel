using System.Runtime.Versioning;

namespace SharedKernel.Secrets.Tests.Unit;

/// <summary>Tests what <see cref="VaultConfiguration.ReadTrusted"/> accepts.</summary>
[Trait(TestTraitNames.CapabilityName, "VaultClient")]
[SupportedOSPlatform("linux")]
public sealed class VaultConfigurationTests
{
    [LinuxTheory]
    [InlineData("""{ "version": 1, "program": "/usr/bin/rbw" }""", "/usr/bin/rbw", null)]
    [InlineData("""{ "version": 1, "program": "~/.cargo/bin/rbw", "distribution": "Example-1.0" }""", "~/.cargo/bin/rbw", "Example-1.0")]
    public async Task A_valid_file_is_read(string json, string program, string? distribution)
    {
        // Arrange
        using var repository = await VerifiedDocumentScenario.WithVault(json);

        // Act
        var configuration = await VaultConfiguration.ReadTrusted(repository.Root, TestContext.Current.CancellationToken);

        // Assert
        configuration.ShouldBe(new VaultConfiguration(1, program, distribution));
    }

    [LinuxTheory]
    [InlineData("""{ "version": 2, "program": "/usr/bin/rbw" }""", "$.version must be 1.")]
    [InlineData("""{ "version": 1, "program": "rbw" }""", "$.program must be an absolute path or start with ~/")]
    [InlineData("""{ "version": 1, "program": "~/../rbw" }""", "$.program must be")]
    [InlineData("""{ "version": 1, "program": "/usr/bin/a:b" }""", "$.program must be")]
    [InlineData("""{ "version": 1, "program": "/usr/bin/" }""", "$.program must be")]
    [InlineData("""{ "version": 1, "program": "/usr/bin/rbw", "distribution": "--exec" }""", "$.distribution must have")]
    [InlineData("""{ "version": 1, "program": "/usr/bin/rbw", "address": "x" }""", "address")]
    [InlineData("""{ "version": 1 }""", "is not valid")]
    public async Task A_file_that_is_not_valid_is_refused(string json, string message)
    {
        // Arrange
        using var repository = await VerifiedDocumentScenario.WithVault(json);
        Func<Task> read = async () => _ = await VaultConfiguration.ReadTrusted(repository.Root, TestContext.Current.CancellationToken);

        // Act
        var exception = await read.ShouldThrow<InvalidOperationException>();

        // Assert
        exception.Message.ShouldStartWith(VaultConfiguration.RelativePath, StringComparison.Ordinal);
        exception.Message.ShouldContain(message, StringComparison.Ordinal);
    }

    [LinuxFact]
    public async Task A_file_that_another_account_can_change_is_refused()
    {
        // Arrange
        using var repository = await VerifiedDocumentScenario.WithVault("""{ "version": 1, "program": "/usr/bin/rbw" }""");
        File.SetUnixFileMode(repository.PathOf(VaultConfiguration.RelativePath), VerifiedDocumentScenario.OwnerOnly | UnixFileMode.OtherWrite);
        Func<Task> read = async () => _ = await VaultConfiguration.ReadTrusted(repository.Root, TestContext.Current.CancellationToken);

        // Act
        var exception = await read.ShouldThrow<InvalidOperationException>();

        // Assert
        exception.Message.ShouldContain("names the program that reads the vault, so", StringComparison.Ordinal);
    }
}
