using System.Text;

namespace SharedKernel.Workstation.Tests.Unit;

/// <summary>Tests which certificates an <see cref="EngineIdentity"/> accepts, and that a refusal quotes none of them.</summary>
[Trait(TestTraitNames.CapabilityName, "Engine")]
public sealed class EngineIdentityTests
{
    [Theory]
    [InlineData("server", EngineRole.Server)]
    [InlineData("client", EngineRole.Client)]
    public void A_document_for_this_end_is_accepted(string name, EngineRole role)
    {
        // Arrange
        var document = EngineCertificates.Document(name, new EngineCertificates(role).Issue());

        // Act
        var identity = EngineIdentity.ParseDocument(document, EngineCertificates.Declaration, role);

        // Assert
        identity.Role.ShouldBe(role);
    }

    [Theory]
    [InlineData("authority-with-path", "The authority must be self-issued")]
    [InlineData("authority-with-other-usage", "The authority must be self-issued")]
    [InlineData("weak-authority-key", "The keys of the authority and the certificate must be")]
    [InlineData("weak-leaf-key", "The keys of the authority and the certificate must be")]
    [InlineData("sha1-authority", "The authority and the certificate must be signed with")]
    [InlineData("sha1-leaf", "The authority and the certificate must be signed with")]
    [InlineData("leaf-with-other-usage", "The certificate must be for a digital signature")]
    [InlineData("leaf-for-other-end", "The certificate must be for a digital signature")]
    [InlineData("leaf-for-both-ends", "The certificate must be for a digital signature")]
    [InlineData("leaf-is-authority", "The certificate must be for a digital signature")]
    [InlineData("other-alternative-name", "The certificate must have the alternative name")]
    [InlineData("other-common-name", "The client certificate must have the declared name")]
    [InlineData("two-common-names", "The client certificate must have the declared name")]
    [InlineData("combined-name", "The client certificate must have the declared name")]
    [InlineData("expired", "The certificate must be valid now")]
    public void A_certificate_that_is_wrong_in_one_way_is_refused(string kind, string reason)
    {
        // Arrange
        var pem = EngineCertificates.Wrong(kind).Issue();
        Action parse = () => _ = EngineIdentity.ParseDocument(EngineCertificates.Document("client", pem), EngineCertificates.Declaration, EngineRole.Client);

        // Act
        var exception = parse.ShouldThrow<InvalidOperationException>();

        // Assert
        exception.Message.ShouldContain(reason, StringComparison.Ordinal);
        exception.ToString().ShouldQuoteNoneOf(pem.Certificate, pem.PrivateKey);
    }

    [Fact]
    public void Rsa_keys_of_2048_bits_are_accepted()
    {
        // Arrange
        var pem = (new EngineCertificates(EngineRole.Client) { RsaKeySizes = (2048, 2048) }).Issue();

        // Act
        var identity = EngineIdentity.ParseDocument(EngineCertificates.Document("client", pem), EngineCertificates.Declaration, EngineRole.Client);

        // Assert
        identity.Role.ShouldBe(EngineRole.Client);
    }

    [Theory]
    [InlineData(EngineCertificates.P256)]
    [InlineData("1.3.132.0.34")]
    [InlineData("1.3.132.0.35")]
    public void The_curves_p_256_p_384_and_p_521_are_accepted(string curve)
    {
        // Arrange
        var pem = (new EngineCertificates(EngineRole.Client) { Curves = (curve, curve) }).Issue();

        // Act
        var identity = EngineIdentity.ParseDocument(EngineCertificates.Document("client", pem), EngineCertificates.Declaration, EngineRole.Client);

        // Assert
        identity.Role.ShouldBe(EngineRole.Client);
    }

    // WHY: macOS has neither secp256k1 nor brainpoolP256r1, so the certificates cannot be made there.
    [LinuxTheory]
    [InlineData("1.3.132.0.10", EngineCertificates.P256)]
    [InlineData(EngineCertificates.P256, "1.3.132.0.10")]
    [InlineData("1.3.36.3.3.2.8.1.1.7", EngineCertificates.P256)]
    [InlineData(EngineCertificates.P256, "1.3.36.3.3.2.8.1.1.7")]
    public void Another_curve_of_the_same_size_is_refused(string authority, string leaf)
    {
        // Arrange
        var pem = (new EngineCertificates(EngineRole.Client) { Curves = (authority, leaf) }).Issue();
        Action parse = () => _ = EngineIdentity.ParseDocument(EngineCertificates.Document("client", pem), EngineCertificates.Declaration, EngineRole.Client);

        // Act
        var exception = parse.ShouldThrow<InvalidOperationException>();

        // Assert
        exception.Message.ShouldBe("The keys of the authority and the certificate must be RSA keys of at least 2048 bits or EC keys on P-256, P-384, or P-521.");
    }

    // WHY: OpenSSL accepts an identifier with one part of 200 bytes, which is above the limit of the .NET reader. It refuses a malformed one itself.
    [LinuxTheory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_curve_identifier_that_cannot_be_read_is_refused_without_quoting_it(bool isAuthority)
    {
        // Arrange
        byte[] curve = [0x06, 0x81, 0xC9, 0x2A, .. Enumerable.Repeat((byte)0xFF, 199), 0x7F];
        var pem = (new EngineCertificates(EngineRole.Client) { EncodedCurves = isAuthority ? (curve, null) : (null, curve) }).Issue();
        Action parse = () => _ = EngineIdentity.ParseDocument(EngineCertificates.Document("client", pem), EngineCertificates.Declaration, EngineRole.Client);

        // Act
        var exception = parse.ShouldThrow<InvalidOperationException>();

        // Assert
        exception.Message.ShouldBe("A certificate or the private key cannot be read, or the key does not belong to the certificate.");
        exception.ToString().ShouldQuoteNoneOf(pem.Certificate, pem.PrivateKey);
    }

    [Fact]
    public void A_server_certificate_for_another_address_is_refused()
    {
        // Arrange
        var pem = new EngineCertificates(EngineRole.Server) { AlternativeName = "192.0.2.1" }.Issue();
        Action parse = () => _ = EngineIdentity.ParseDocument(EngineCertificates.Document("server", pem), EngineCertificates.Declaration, EngineRole.Server);

        // Act
        var exception = parse.ShouldThrow<InvalidOperationException>();

        // Assert
        exception.Message.ShouldContain("The certificate must have the alternative name", StringComparison.Ordinal);
    }

    [Fact]
    public void The_authority_of_another_connection_is_refused()
    {
        // Arrange
        var own = new EngineCertificates(EngineRole.Client).Issue();
        own.Ca = new EngineCertificates(EngineRole.Client).Issue().Ca;
        Action parse = () => _ = EngineIdentity.ParseDocument(EngineCertificates.Document("client", own), EngineCertificates.Declaration, EngineRole.Client);

        // Act
        var exception = parse.ShouldThrow<InvalidOperationException>();

        // Assert
        exception.Message.ShouldContain("issued directly by the authority", StringComparison.Ordinal);
    }

    [Fact]
    public void The_private_key_of_another_certificate_is_refused_without_quoting_it()
    {
        // Arrange
        var mixed = new EngineCertificates(EngineRole.Client).Issue();
        mixed.PrivateKey = new EngineCertificates(EngineRole.Client).Issue().PrivateKey;
        Action parse = () => _ = EngineIdentity.ParseDocument(EngineCertificates.Document("client", mixed), EngineCertificates.Declaration, EngineRole.Client);

        // Act
        var exception = parse.ShouldThrow<InvalidOperationException>();

        // Assert
        exception.Message.ShouldContain("the key does not belong to the certificate", StringComparison.Ordinal);
        exception.ToString().ShouldQuoteNoneOf(mixed.Certificate, mixed.PrivateKey);
    }

    [Theory]
    [InlineData("two-certificates")]
    [InlineData("other-label")]
    [InlineData("no-pem")]
    public void Anything_but_one_pem_block_of_the_expected_kind_is_refused(string kind)
    {
        // Arrange
        var pem = new EngineCertificates(EngineRole.Client).Issue();
        pem = kind switch
        {
            "two-certificates" => pem with { Certificate = pem.Certificate + "\n" + pem.Ca },
            "other-label" => pem with { PrivateKey = pem.PrivateKey.Replace("PRIVATE KEY", "EC PRIVATE KEY", StringComparison.Ordinal) },
            _ => pem with { Ca = "example" },
        };
        Action parse = () => _ = EngineIdentity.ParseDocument(EngineCertificates.Document("client", pem), EngineCertificates.Declaration, EngineRole.Client);

        // Act
        var exception = parse.ShouldThrow<InvalidOperationException>();

        // Assert
        exception.Message.ShouldContain("exactly one PEM block", StringComparison.Ordinal);
    }

    [Fact]
    public void A_document_for_the_other_end_is_refused()
    {
        // Arrange
        var document = EngineCertificates.Document("server", new EngineCertificates(EngineRole.Server).Issue());
        Action parse = () => _ = EngineIdentity.ParseDocument(document, EngineCertificates.Declaration, EngineRole.Client);

        // Act
        var exception = parse.ShouldThrow<InvalidOperationException>();

        // Assert
        exception.Message.ShouldBe("The document of the engine identity must have the role client on this host.");
    }

    [Theory]
    [InlineData("""{ "version": 1, "role": "client", "extra": "example-secret" }""")]
    [InlineData("""{ "version": 1, "role": "example-secret" """)]
    public void A_document_that_is_not_valid_is_refused_without_quoting_it(string document)
    {
        // Arrange
        Action parse = () => _ = EngineIdentity.ParseDocument(Encoding.UTF8.GetBytes(document), EngineCertificates.Declaration, EngineRole.Client);

        // Act
        var exception = parse.ShouldThrow<InvalidOperationException>();

        // Assert
        exception.ToString().ShouldNotContain("example-secret", StringComparison.Ordinal);
    }

    [Fact]
    public void A_document_above_the_size_limit_is_refused()
    {
        // Arrange
        Action parse = () => _ = EngineIdentity.ParseDocument(new byte[(32 * 1024) + 1], EngineCertificates.Declaration, EngineRole.Client);

        // Act
        var exception = parse.ShouldThrow<InvalidOperationException>();

        // Assert
        exception.Message.ShouldBe("The document of the engine identity is larger than 32 KiB.");
    }
}
