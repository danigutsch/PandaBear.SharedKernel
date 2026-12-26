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

    [Theory]
    [InlineData("{\"token\":\"" + Marker + "\",\"token\":\"other\"}")]
    [InlineData("{\"nested\":[{\"" + Marker + "\":1,\"" + Marker + "\":2}]}")]
    [InlineData("\"" + Marker + "\"")]
    public async Task Ambiguous_plaintext_is_refused_erased_and_not_repeated(string plaintext)
    {
        // Arrange
        using var repository = VerifiedDocumentScenario.Exact();
        using var completed = FakeToolRunner.Result(0, plaintext);
        var sops = new ProcessSopsTool(new FakeToolRunner(_ => completed), "/usr/local/bin/sops");
        var read = await repository.Read();
        var document = read.ShouldBeSuccess();

        // Act
        var result = await document.Decrypt(sops, Identity, TestContext.Current.CancellationToken);

        // Assert
        result.ErrorDetails.ShouldNotBeNull().Detail.ShouldNotContain(Marker, StringComparison.Ordinal);
        completed.StandardOutput.IsDisposed.ShouldBeTrue("refused plaintext is overwritten");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Decrypted_yaml_is_returned_only_when_the_caller_accepts_unchecked_names(bool accepted)
    {
        // Arrange
        using var repository = VerifiedDocumentScenario.WithYaml(TestRecipients.First, TestRecipients.Second);
        const string yaml = "token: " + Marker + "\ntoken: other\n";
        var runs = 0;
        string? copy = null;
        var sops = new ProcessSopsTool(
            new FakeToolRunner(request =>
            {
                runs++;
                copy = request.Arguments[^1];
                return FakeToolRunner.Result(0, yaml);
            }),
            "/usr/local/bin/sops");
        var read = await repository.Read(VerifiedDocumentScenario.YamlDocument);
        var document = read.ShouldBeSuccess();

        // Act
        var result = await document.Decrypt(sops, Identity, allowYamlWithUncheckedDuplicateNames: accepted, TestContext.Current.CancellationToken);
        var plain = await document.Decrypt(sops, Identity, TestContext.Current.CancellationToken);

        // Assert
        plain.ErrorDetails.ShouldNotBeNull().Detail.ShouldContain("YAML", StringComparison.Ordinal);
        result.IsSuccess.ShouldBe(accepted);
        runs.ShouldBe(accepted ? 1 : 0);
        if (accepted)
        {
            using var plaintext = result.Value;
            plaintext.RevealUtf8().ShouldBe(yaml);
            Path.GetFileName(copy).ShouldBe("document.sops.yaml");
        }
    }

    [Fact]
    public async Task Accepting_unchecked_yaml_names_does_not_accept_repeated_JSON_names()
    {
        // Arrange
        using var repository = VerifiedDocumentScenario.Exact();
        using var completed = FakeToolRunner.Result(0, "{\"Token\":1,\"token\":2}");
        var sops = new ProcessSopsTool(new FakeToolRunner(_ => completed), "/usr/local/bin/sops");
        var read = await repository.Read();
        var document = read.ShouldBeSuccess();

        // Act
        var result = await document.Decrypt(sops, Identity, allowYamlWithUncheckedDuplicateNames: true, TestContext.Current.CancellationToken);

        // Assert
        result.ErrorDetails.ShouldNotBeNull().Detail.ShouldContain("distinct member names", StringComparison.Ordinal);
        completed.StandardOutput.IsDisposed.ShouldBeTrue("refused plaintext is overwritten");
    }

    [Fact]
    public async Task Plaintext_is_erased_when_the_private_copy_cannot_be_removed()
    {
        // Arrange
        using var repository = VerifiedDocumentScenario.Exact();
        using var completed = FakeToolRunner.Result(0, $"{{\"token\":\"{Marker}\"}}");
        var sops = new ProcessSopsTool(
            new FakeToolRunner(request =>
            {
                // WHY: Removing a directory that is already gone fails on every platform.
                Directory.Delete(Path.GetDirectoryName(request.Arguments[^1])!, recursive: true);
                return completed;
            }),
            "/usr/local/bin/sops");
        var read = await repository.Read();
        var document = read.ShouldBeSuccess();

        // Act
        var decrypt = async () => await document.Decrypt(sops, Identity, TestContext.Current.CancellationToken);

        // Assert
        await decrypt.ShouldThrow<DirectoryNotFoundException>();
        completed.StandardOutput.IsDisposed.ShouldBeTrue("plaintext that is not returned is overwritten");
    }

    [Fact]
    public async Task A_canceled_decryption_leaves_no_private_copy()
    {
        // Arrange
        using var repository = VerifiedDocumentScenario.Exact();
        string? copy = null;
        var sops = new ProcessSopsTool(
            new FakeToolRunner(request =>
            {
                copy = request.Arguments[^1];
                throw new OperationCanceledException();
            }),
            "/usr/local/bin/sops");
        var read = await repository.Read();
        var document = read.ShouldBeSuccess();

        // Act
        var decrypt = async () => await document.Decrypt(sops, Identity, TestContext.Current.CancellationToken);

        // Assert
        await decrypt.ShouldThrow<OperationCanceledException>();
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
