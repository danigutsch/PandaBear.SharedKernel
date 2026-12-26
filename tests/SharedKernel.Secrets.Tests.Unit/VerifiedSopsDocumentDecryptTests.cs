using System.Text;
using SharedKernel.Results;

namespace SharedKernel.Secrets.Tests.Unit;

/// <summary>Tests that a verified document is decrypted from its snapshot and that ambiguous plaintext is refused.</summary>
[Trait(TestTraitNames.CapabilityName, "Secrets")]
public sealed class VerifiedSopsDocumentDecryptTests
{
    private const string Marker = "synthetic-private-value";
    private static readonly AgeIdentityRef Identity = AgeIdentityRef.Create(Path.GetFullPath("identity.txt")).ShouldBeSuccess();

    [Fact]
    public async Task The_checked_bytes_are_decrypted_even_when_the_file_changed_afterwards()
    {
        // Arrange
        using var repository = VerifiedDocumentScenario.Exact();
        using var secret = SecretBytes.CopyOf(Encoding.UTF8.GetBytes($"{{\"token\":\"{Marker}\"}}"));
        var sops = new FakeSopsTool(_ => Result.Ok(secret));
        var read = await repository.Read();
        var document = read.ShouldBeSuccess();
        repository.Write(VerifiedDocumentScenario.Document, "replaced");

        // Act
        var result = await document.Decrypt(sops, Identity, TestContext.Current.CancellationToken);

        // Assert
        result.ShouldBeSuccess().RevealUtf8().ShouldBe($"{{\"token\":\"{Marker}\"}}");
        sops.Contents.ShouldHaveSingleItem().ShouldBe(document.Ciphertext.ToArray());
        var copy = sops.Files.ShouldHaveSingleItem();
        copy.ShouldNotContain(repository.Root, StringComparison.Ordinal);
        Path.GetDirectoryName(copy).ShouldNotBeNull().ShouldNotExistAsDirectory();
    }

    [Theory]
    [InlineData("{\"token\":\"" + Marker + "\",\"token\":\"other\"}", false)]
    [InlineData("{\"nested\":[{\"" + Marker + "\":1,\"" + Marker + "\":2}]}", false)]
    [InlineData("{\"Token\":\"" + Marker + "\",\"token\":\"other\"}", true)]
    [InlineData("\"" + Marker + "\"", true)]
    public async Task Ambiguous_JSON_is_refused_erased_and_not_repeated_whatever_is_allowed_for_yaml(string plaintext, bool allowYaml)
    {
        // Arrange
        using var repository = VerifiedDocumentScenario.Exact();
        using var secret = SecretBytes.CopyOf(Encoding.UTF8.GetBytes(plaintext));
        var sops = new FakeSopsTool(_ => Result.Ok(secret));
        var read = await repository.Read();
        var document = read.ShouldBeSuccess();

        // Act
        var result = await document.Decrypt(sops, Identity, allowYaml, TestContext.Current.CancellationToken);

        // Assert
        result.ErrorDetails.ShouldNotBeNull().Detail.ShouldBe("The decrypted document is not a JSON object with distinct member names.");
        secret.IsDisposed.ShouldBeTrue("refused plaintext is overwritten");
    }

    [Fact]
    public async Task A_yaml_document_is_decrypted_only_when_the_caller_accepts_unchecked_names()
    {
        // Arrange
        using var repository = VerifiedDocumentScenario.WithYaml(TestRecipients.First, TestRecipients.Second);
        const string yaml = "token: " + Marker + "\ntoken: other\n";
        using var secret = SecretBytes.CopyOf(Encoding.UTF8.GetBytes(yaml));
        var sops = new FakeSopsTool(_ => Result.Ok(secret));
        var read = await repository.Read(VerifiedDocumentScenario.YamlDocument);
        var document = read.ShouldBeSuccess();

        // Act
        var refused = await document.Decrypt(sops, Identity, TestContext.Current.CancellationToken);
        var runsWhenRefused = sops.Files.Count;
        var accepted = await document.Decrypt(sops, Identity, allowYamlWithUncheckedDuplicateNames: true, TestContext.Current.CancellationToken);

        // Assert
        refused.ErrorDetails.ShouldNotBeNull().Detail.ShouldContain("YAML", StringComparison.Ordinal);
        runsWhenRefused.ShouldBe(0);
        accepted.ShouldBeSuccess().RevealUtf8().ShouldBe(yaml);
        Path.GetFileName(sops.Files.ShouldHaveSingleItem()).ShouldBe("document.sops.yaml");
    }

    [Fact]
    public async Task A_failed_decryption_keeps_the_providers_error()
    {
        // Arrange
        using var repository = VerifiedDocumentScenario.Exact();
        var sops = new FakeSopsTool(static _ => Result.Error<SecretBytes>("no matching identity"));
        var read = await repository.Read();
        var document = read.ShouldBeSuccess();

        // Act
        var result = await document.Decrypt(sops, Identity, TestContext.Current.CancellationToken);

        // Assert
        result.ErrorDetails.ShouldNotBeNull().Detail.ShouldBe("no matching identity");
    }

    [Fact]
    public async Task Plaintext_is_erased_when_the_private_copy_cannot_be_removed()
    {
        // Arrange
        using var repository = VerifiedDocumentScenario.Exact();
        using var secret = SecretBytes.CopyOf(Encoding.UTF8.GetBytes($"{{\"token\":\"{Marker}\"}}"));
        var sops = new FakeSopsTool(copy =>
        {
            // WHY: Removing a directory that is already gone fails on every platform.
            Directory.Delete(Path.GetDirectoryName(copy)!, recursive: true);
            return Result.Ok(secret);
        });
        var read = await repository.Read();
        var document = read.ShouldBeSuccess();

        // Act
        var decrypt = async () => await document.Decrypt(sops, Identity, TestContext.Current.CancellationToken);

        // Assert
        await decrypt.ShouldThrow<DirectoryNotFoundException>();
        secret.IsDisposed.ShouldBeTrue("plaintext that is not returned is overwritten");
    }

    [Fact]
    public async Task A_canceled_decryption_leaves_no_private_copy()
    {
        // Arrange
        using var repository = VerifiedDocumentScenario.Exact();
        var sops = new FakeSopsTool(static _ => throw new OperationCanceledException());
        var read = await repository.Read();
        var document = read.ShouldBeSuccess();

        // Act
        var decrypt = async () => await document.Decrypt(sops, Identity, TestContext.Current.CancellationToken);

        // Assert
        await decrypt.ShouldThrow<OperationCanceledException>();
        Path.GetDirectoryName(sops.Files.ShouldHaveSingleItem()).ShouldNotBeNull().ShouldNotExistAsDirectory();
    }
}
