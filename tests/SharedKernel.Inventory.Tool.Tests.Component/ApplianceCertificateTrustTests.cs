using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Checks explicit TLS anchor bundles.</summary>
public sealed class ApplianceCertificateTrustTests
{
    [Fact]
    public async Task Loads_the_declared_pem_file()
    {
        // Arrange
        using var root = new TemporaryDirectory();
        using var key = ECDsa.Create();
        var request = new CertificateRequest("CN=fixture", key, HashAlgorithmName.SHA256);
        using var cert = request.CreateSelfSigned(DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch.AddDays(1));
        var path = Path.Join(root.Path, "fixture.pem");
        await File.WriteAllTextAsync(path, cert.ExportCertificatePem(), TestContext.Current.CancellationToken);

        // Act
        using var trust = ApplianceCertificateTrust.Open(path);

        // Assert
        trust.Invoker.ShouldNotBeNull();
    }

    [Fact]
    public async Task Refuses_an_empty_bundle_without_using_platform_fallback()
    {
        // Arrange
        using var root = new TemporaryDirectory();
        var path = Path.Join(root.Path, "empty.pem");
        await File.WriteAllTextAsync(path, "unrelated", TestContext.Current.CancellationToken);

        // Act
        Action open = () => ApplianceCertificateTrust.Open(path).Dispose();

        // Assert
        open.ShouldThrow<InvalidDataException>();
    }
}
