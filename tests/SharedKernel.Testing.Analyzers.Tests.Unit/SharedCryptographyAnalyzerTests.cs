using System.Globalization;

namespace SharedKernel.Testing.Analyzers.Tests.Unit;

/// <summary>Tests the SKTEST029 rule that reports a static key or hash object.</summary>
public sealed class SharedCryptographyAnalyzerTests
{
    private const string DiagnosticId = TestingDiagnosticIds.SharedCryptographyObject;

    [Theory]
    [InlineData("private static readonly RSA Key = RSA.Create(2048);", "RSA")]
    [InlineData("private static readonly System.Lazy<RSA> Key = new(() => RSA.Create(2048));", "RSA")]
    [InlineData("public static ECDsa Key { get; } = ECDsa.Create();", "ECDsa")]
    [InlineData("private static Aes? Key;", "Aes")]
    [InlineData("private static readonly HMACSHA256 Key = new([1]);", "HMACSHA256")]
    [InlineData("private static readonly IncrementalHash Key = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);", "IncrementalHash")]
    public async Task A_static_key_or_hash_object_is_reported(string member, string type)
    {
        // Arrange
        var source = SharedCryptographyTestSource.Create(member);

        // Act
        var diagnostics = await AnalyzerTestHarness.GetDiagnosticsById(DiagnosticId, source);

        // Assert
        var diagnostic = diagnostics.ShouldHaveSingleItem();
        diagnostic.GetMessage(CultureInfo.InvariantCulture).ShouldBe(
            $"'Key' shares an object of type '{type}' between threads, but it is not thread-safe; share the exported key or the bytes and create the object where it is used");
        var sourceText = await diagnostic.Location.SourceTree.ShouldNotBeNull().GetTextAsync(TestContext.Current.CancellationToken);
        sourceText.ToString(diagnostic.Location.SourceSpan).ShouldBe("Key");
    }

    [Theory]
    [InlineData("private readonly RSA key = RSA.Create(2048);")]
    [InlineData("[System.ThreadStatic] private static RSA? key;")]
    [InlineData("private static readonly System.Lazy<string> Pem = new(() => { using var key = RSA.Create(2048); return key.ExportPkcs8PrivateKeyPem(); });")]
    [InlineData("public static RSA Key { get { return RSA.Create(2048); } }")]
    [InlineData("public static RSA Create() { return RSA.Create(2048); }")]
    [InlineData("private static readonly HashAlgorithmName Name = HashAlgorithmName.SHA256;")]
    public async Task An_object_of_one_owner_or_exported_text_is_not_reported(string member)
    {
        // Arrange
        var source = SharedCryptographyTestSource.Create(member);

        // Act
        var diagnostics = await AnalyzerTestHarness.GetDiagnosticsById(DiagnosticId, source);

        // Assert
        diagnostics.ShouldBeEmpty();
    }
}
