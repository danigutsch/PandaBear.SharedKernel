using System.Security.Cryptography.X509Certificates;
using System.Text;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Pins the chain policy and refusals of the declared endpoint trust.</summary>
public sealed class EndpointTrustPolicyTests
{
    private static readonly DateTimeOffset Now = new(2026, 6, 1, 0, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Without_a_bundle_the_policy_uses_the_system_store_and_never_checks_revocation_or_downloads(bool ignoreTime)
    {
        // Arrange
        using var trust = EndpointTrust.Open(null);

        // Act
        var policy = trust.Policy(ignoreTime);

        // Assert
        trust.Description.ShouldBe("the system store");
        policy.TrustMode.ShouldBe(X509ChainTrustMode.System);
        policy.CustomTrustStore.Count.ShouldBe(0);
        policy.RevocationMode.ShouldBe(X509RevocationMode.NoCheck);
        policy.DisableCertificateDownloads.ShouldBeTrue();
        policy.ApplicationPolicy.Count.ShouldBe(1);
        policy.ApplicationPolicy[0].Value.ShouldBe("1.3.6.1.5.5.7.3.1");
        policy.VerificationFlags.ShouldBe(ignoreTime ? X509VerificationFlags.IgnoreNotTimeValid : X509VerificationFlags.NoFlag);
    }

    [Fact]
    public void A_declared_bundle_is_the_only_trust_anchor()
    {
        // Arrange
        using var pki = new EndpointPki("fixture-root", Now);
        using var trust = EndpointTrust.Open(Encoding.ASCII.GetBytes(pki.AuthorityPem));

        // Act
        var policy = trust.Policy(ignoreTime: false);

        // Assert
        trust.Description.ShouldBe("the declared CA bundle");
        policy.TrustMode.ShouldBe(X509ChainTrustMode.CustomRootTrust);
        policy.CustomTrustStore.Count.ShouldBe(1);
        policy.VerificationFlags.ShouldBe(X509VerificationFlags.NoFlag);
    }

    [Fact]
    public void A_bundle_with_a_broken_certificate_body_is_refused_by_name()
    {
        // Act
        Action open = () => EndpointTrust.Open("-----BEGIN CERTIFICATE-----\nAAAA\n-----END CERTIFICATE-----\n"u8.ToArray()).Dispose();

        // Assert
        open.ShouldThrow<InvalidDataException>().Message.ShouldBe("The declared CA bundle is not PEM.");
    }

    [Fact]
    public void A_bundle_without_any_certificate_is_refused_by_name()
    {
        // Act
        Action open = () => EndpointTrust.Open("unrelated"u8.ToArray()).Dispose();

        // Assert
        open.ShouldThrow<InvalidDataException>().Message.ShouldBe("The declared CA bundle holds no certificate.");
    }

    [Fact]
    public void A_certificate_from_the_declared_authority_is_trusted_even_when_expired_and_one_from_another_authority_is_not()
    {
        // Arrange
        using var pki = new EndpointPki("fixture-root", Now);
        using var other = new EndpointPki("other-root", Now);
        using var trusted = pki.Issue(Now.AddDays(-30), Now.AddDays(-1), "host.example.test");
        using var foreign = other.Issue(Now.AddDays(-1), Now.AddDays(30), "host.example.test");

        // Act
        using var trust = EndpointTrust.Open(Encoding.ASCII.GetBytes(pki.AuthorityPem));

        // Assert
        trust.Untrusted(trusted, []).ShouldBeNull();
        trust.Untrusted(foreign, [])!.ShouldNotBeEmpty();
    }

    [Fact]
    public void A_certificate_issued_by_an_intermediate_is_trusted_only_when_the_intermediate_is_presented()
    {
        // Arrange
        using var pki = new EndpointPki("fixture-root", Now);
        using var intermediate = pki.Subordinate("fixture-intermediate", Now);
        using var leaf = intermediate.Issue(Now.AddDays(-1), Now.AddDays(30), "host.example.test");
        using var link = intermediate.AuthorityCertificate;

        // Act
        using var trust = EndpointTrust.Open(Encoding.ASCII.GetBytes(pki.AuthorityPem));

        // Assert
        trust.Untrusted(leaf, [link]).ShouldBeNull();
        trust.Untrusted(leaf, [])!.ShouldContain("PartialChain", StringComparison.Ordinal);
    }

    [Fact]
    public void A_certificate_without_server_authentication_usage_is_not_trusted()
    {
        // Arrange
        using var pki = new EndpointPki("fixture-root", Now);
        using var leaf = pki.IssueForClientAuthentication(Now.AddDays(-1), Now.AddDays(30), "host.example.test");

        // Act
        using var trust = EndpointTrust.Open(Encoding.ASCII.GetBytes(pki.AuthorityPem));

        // Assert
        trust.Untrusted(leaf, [])!.ShouldContain("NotValidForUsage", StringComparison.Ordinal);
    }
}
