using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Aspire.Hosting;

namespace SharedKernel.Aspire.Hosting.Tests.Component;

/// <summary>Tests the generated key ring directory and certificate of a local run.</summary>
public sealed class GeneratedProtectionMaterialTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "protection-" + Guid.NewGuid().ToString("N"));

    /// <inheritdoc />
    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    [Fact]
    public async Task A_local_run_gets_a_private_key_directory_a_certificate_and_the_settings()
    {
        // Arrange
        var builder = DistributedApplication.CreateBuilder([$"--Payments:GeneratedDirectory={_root}"]);
        var api = builder.AddContainer("api", "image");

        // Act
        api.WithGeneratedProtectionMaterial(ProtectionOptions.Configure);
        var variables = await EnvironmentVariables.Of(api.Resource);

        // Assert
        variables["Payments__Enabled"].ShouldBe("true");
        variables["Payments__BusinessTimeZone"].ShouldBe("UTC");
        variables["Payments__Protection__KeyDirectory"].ShouldBe(Path.Combine(_root, "keys"));
        variables["Payments__Protection__CertificatePath"].ShouldBe(Path.Combine(_root, "protection.pfx"));
        Directory.Exists(Path.Combine(_root, "keys")).ShouldBeTrue();
        using var certificate = X509CertificateLoader.LoadPkcs12FromFile(Path.Combine(_root, "protection.pfx"), null);
        certificate.HasPrivateKey.ShouldBeTrue();
        certificate.Subject.ShouldBe("CN=Test local");
        if (!OperatingSystem.IsWindows())
        {
            File.GetUnixFileMode(Path.Combine(_root, "protection.pfx")).ShouldBe(UnixFileMode.UserRead | UnixFileMode.UserWrite);
            File.GetUnixFileMode(_root).ShouldBe(UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
    }

    [Fact]
    public void A_usable_certificate_and_its_key_ring_are_kept()
    {
        // Arrange
        var first = DistributedApplication.CreateBuilder([$"--Payments:GeneratedDirectory={_root}"]);
        first.AddContainer("api", "image").WithGeneratedProtectionMaterial(ProtectionOptions.Configure);
        var keyFile = Path.Combine(_root, "keys", "key.xml");
        File.WriteAllText(keyFile, "key");
        var before = File.ReadAllBytes(Path.Combine(_root, "protection.pfx"));
        var second = DistributedApplication.CreateBuilder([$"--Payments:GeneratedDirectory={_root}"]);

        // Act
        second.AddContainer("api", "image").WithGeneratedProtectionMaterial(ProtectionOptions.Configure);

        // Assert
        File.ReadAllBytes(Path.Combine(_root, "protection.pfx")).ShouldBe(before);
        File.Exists(keyFile).ShouldBeTrue();
    }

    [Fact]
    public void An_unreadable_certificate_is_replaced_and_the_orphaned_key_ring_is_moved_aside()
    {
        // Arrange
        Directory.CreateDirectory(Path.Combine(_root, "keys"));
        File.WriteAllText(Path.Combine(_root, "keys", "key.xml"), "key");
        File.WriteAllText(Path.Combine(_root, "protection.pfx"), "not a certificate");
        var builder = DistributedApplication.CreateBuilder([$"--Payments:GeneratedDirectory={_root}"]);

        // Act
        builder.AddContainer("api", "image").WithGeneratedProtectionMaterial(ProtectionOptions.Configure);

        // Assert
        using var certificate = X509CertificateLoader.LoadPkcs12FromFile(Path.Combine(_root, "protection.pfx"), null);
        certificate.HasPrivateKey.ShouldBeTrue();
        Directory.GetDirectories(_root, "keys.bak-*").ShouldHaveSingleItem();
        File.Exists(Path.Combine(Directory.GetDirectories(_root, "keys.bak-*")[0], "key.xml")).ShouldBeTrue();
        Directory.GetFiles(Path.Combine(_root, "keys")).ShouldBeEmpty();
    }

    [Fact]
    public void A_certificate_that_expires_within_the_renewal_window_is_replaced()
    {
        // Arrange
        Directory.CreateDirectory(_root);
        using (var rsa = RSA.Create(2048))
        {
            var request = new CertificateRequest("CN=Expiring", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
            using var expiring = request.CreateSelfSigned(TimeProvider.System.GetUtcNow().AddDays(-5), TimeProvider.System.GetUtcNow().AddDays(10));
            File.WriteAllBytes(Path.Combine(_root, "protection.pfx"), expiring.Export(X509ContentType.Pfx));
        }

        var builder = DistributedApplication.CreateBuilder([$"--Payments:GeneratedDirectory={_root}"]);

        // Act
        builder.AddContainer("api", "image").WithGeneratedProtectionMaterial(ProtectionOptions.Configure);

        // Assert
        using var certificate = X509CertificateLoader.LoadPkcs12FromFile(Path.Combine(_root, "protection.pfx"), null);
        certificate.Subject.ShouldBe("CN=Test local");
    }

    [Theory]
    [InlineData("--Payments:Enabled=false")]
    [InlineData("--Payments:Protection:KeyDirectory=/somewhere")]
    [InlineData("--Payments:Protection:CertificatePath=/somewhere.pfx")]
    public async Task An_existing_setup_is_never_overridden(string setting)
    {
        // Arrange
        var builder = DistributedApplication.CreateBuilder([setting, $"--Payments:GeneratedDirectory={_root}"]);
        var api = builder.AddContainer("api", "image");

        // Act
        api.WithGeneratedProtectionMaterial(ProtectionOptions.Configure);
        var variables = await EnvironmentVariables.Of(api.Resource);

        // Assert
        variables.Keys.ShouldNotContain(key => key.StartsWith("Payments__", StringComparison.Ordinal));
        Directory.Exists(_root).ShouldBeFalse();
    }

    [Fact]
    public void A_publish_provides_its_own_material()
    {
        // Arrange
        var builder = DistributedApplication.CreateBuilder(["--operation", "publish", $"--Payments:GeneratedDirectory={_root}"]);

        // Act
        builder.AddContainer("api", "image").WithGeneratedProtectionMaterial(ProtectionOptions.Configure);

        // Assert
        Directory.Exists(_root).ShouldBeFalse();
    }

    [Theory]
    [InlineData("", "App", "CN=x")]
    [InlineData("Payments", "", "CN=x")]
    [InlineData("Payments", "App", "")]
    [InlineData("Payments", "../App", "CN=x")]
    public void Missing_or_path_like_options_are_refused(string section, string application, string subject)
    {
        // Arrange
        var builder = DistributedApplication.CreateBuilder([]);
        var api = builder.AddContainer("api", "image");

        // Act
        var configure = () => api.WithGeneratedProtectionMaterial(options =>
        {
            options.ConfigurationSection = section;
            options.ApplicationDirectoryName = application;
            options.CertificateSubject = subject;
        });

        // Assert
        configure.ShouldThrow<ArgumentException>();
    }
}
