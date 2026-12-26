using System.Text;

namespace SharedKernel.Secrets.Sops.Tests.Unit;

/// <summary>Tests that a verified document is decrypted from its snapshot and that ambiguous plaintext is refused.</summary>
[Trait(TestTraitNames.CapabilityName, "Secrets")]
public sealed class VerifiedDecryptionTests
{
    private const string Marker = "synthetic-private-value";
    private static readonly AgeIdentityRef Identity = AgeIdentityRef.Create("/keys/id.txt").ShouldBeSuccess();

    [Fact]
    public async Task The_checked_bytes_are_decrypted_even_when_the_file_changed_afterwards()
    {
        // Arrange
        using var repository = VerifiedDocumentScenario.Exact();
        string? copy = null;
        byte[] seen = [];
        var sops = new ProcessSopsTool(
            new FakeToolRunner(request =>
            {
                copy = request.Arguments[^1];
                seen = File.ReadAllBytes(copy);
                return FakeToolRunner.Result(0, $"{{\"token\":\"{Marker}\"}}");
            }),
            "/usr/local/bin/sops");
        var read = await repository.Read();
        var document = read.ShouldBeSuccess();
        repository.Write(VerifiedDocumentScenario.Document, "replaced");

        // Act
        var result = await document.Decrypt(sops, Identity, TestContext.Current.CancellationToken);

        // Assert
        using var plaintext = result.ShouldBeSuccess();
        plaintext.RevealUtf8().ShouldBe($"{{\"token\":\"{Marker}\"}}");
        seen.ShouldBe(document.Ciphertext.ToArray());
        copy.ShouldNotBeNull().ShouldNotContain(repository.Root, StringComparison.Ordinal);
        Path.GetDirectoryName(copy).ShouldNotBeNull().ShouldNotExistAsDirectory();
    }

    [Fact]
    public async Task A_failed_decryption_is_an_error_without_the_programs_output()
    {
        // Arrange
        using var repository = VerifiedDocumentScenario.Exact();
        var sops = new ProcessSopsTool(new FakeToolRunner(static _ => FakeToolRunner.Result(128, Marker, "Failed to get the data key")), "/usr/local/bin/sops");
        var read = await repository.Read();
        var document = read.ShouldBeSuccess();

        // Act
        var result = await document.Decrypt(sops, Identity, TestContext.Current.CancellationToken);

        // Assert
        result.ErrorDetails.ShouldNotBeNull().Detail.ShouldBe("sops exited with code 128: Failed to get the data key");
    }

    [RealToolsFact]
    public async Task A_real_document_is_verified_and_decrypted_and_another_identity_cannot()
    {
        // Arrange
        var token = TestContext.Current.CancellationToken;
        using var keys = await RealSopsScenario.WithTwoKeys(token);
        var encrypted = await keys.Sops.Encrypt(SopsFormat.Json, AgeRecipientSet.Create([keys.RecipientA]).ShouldBeSuccess(), Encoding.UTF8.GetBytes($"{{\"token\":\"{Marker}\"}}"), token);
        using var repository = VerifiedDocumentScenario.For(keys.RecipientA, encrypted.ShouldBeSuccess());
        var read = await repository.Read();
        var document = read.ShouldBeSuccess();

        // Act
        var result = await document.Decrypt(keys.Sops, keys.IdentityA, token);
        var refused = await document.Decrypt(keys.Sops, keys.IdentityB, token);

        // Assert
        using var plaintext = result.ShouldBeSuccess();
        plaintext.RevealUtf8().ShouldContain(Marker, StringComparison.Ordinal);
        refused.IsFailure.ShouldBeTrue();
    }
}
