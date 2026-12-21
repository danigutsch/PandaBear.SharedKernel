using System.Net.Security;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Proves what is kept from a handshake that presented nothing, a lone certificate, or a name mismatch.</summary>
public sealed class EndpointPresentedCertificateTests
{
    [Fact]
    public void A_handshake_that_presented_no_certificate_keeps_nothing()
    {
        // Arrange
        var presented = new EndpointPresentedCertificate();

        // Act
        presented.Keep(null, null, SslPolicyErrors.RemoteCertificateNotAvailable);

        // Assert
        presented.Leaf.ShouldBeNull();
        presented.Others.ShouldBeEmpty();
        presented.Covered.ShouldBeFalse();
    }

    [Fact]
    public void A_lone_certificate_is_kept_without_a_chain_and_covers_the_name_unless_the_platform_says_otherwise()
    {
        // Arrange
        var now = TimeProvider.System.GetUtcNow();
        using var pki = new EndpointPki("Lab CA", now);
        using var certificate = pki.Issue(now.AddDays(-1), now.AddDays(30), "app.example.test");
        var covered = new EndpointPresentedCertificate();

        // Act
        covered.Keep(certificate, null, SslPolicyErrors.RemoteCertificateChainErrors);

        // Assert
        covered.Leaf.ShouldNotBeNull().Subject.ShouldBe("CN=app.example.test");
        covered.Others.ShouldBeEmpty();
        covered.Covered.ShouldBeTrue();
        var mismatched = new EndpointPresentedCertificate();
        mismatched.Keep(certificate, null, SslPolicyErrors.RemoteCertificateNameMismatch);
        mismatched.Covered.ShouldBeFalse();
        covered.Leaf.Dispose();
        mismatched.Leaf!.Dispose();
    }
}
