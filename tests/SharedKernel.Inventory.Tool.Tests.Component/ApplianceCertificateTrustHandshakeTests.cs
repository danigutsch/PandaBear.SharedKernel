namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Pins what the declared root bundle lets a TLS handshake accept: only a current server certificate for the right address from a declared authority.</summary>
public sealed class ApplianceCertificateTrustHandshakeTests
{
    private static readonly DateTimeOffset Now = TimeProvider.System.GetUtcNow();

    [Fact]
    public async Task A_server_certificate_from_the_declared_authority_for_the_address_is_accepted()
    {
        // Arrange
        using var pki = new EndpointPki("fixture-root", Now);
        using var server = new HttpsEndpoint(pki.Issue(Now.AddDays(-1), Now.AddDays(40), "127.0.0.1"), "service ready");
        using var directory = new TemporaryDirectory();
        using var trust = await ApplianceTlsExercise.Open(directory, pki.AuthorityPem);

        using var response = await ApplianceTlsExercise.Get(trust, server.Port);

        // Act
        var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        // Assert
        body.ShouldBe("service ready");
    }

    [Fact]
    public async Task A_certificate_from_an_authority_that_is_not_declared_is_refused()
    {
        // Arrange
        using var declared = new EndpointPki("declared-root", Now);
        using var other = new EndpointPki("other-root", Now);
        using var server = new HttpsEndpoint(other.Issue(Now.AddDays(-1), Now.AddDays(40), "127.0.0.1"), "service ready");
        using var directory = new TemporaryDirectory();
        using var trust = await ApplianceTlsExercise.Open(directory, declared.AuthorityPem);

        // Act
        var handshake = ApplianceTlsExercise.Handshake(trust, server.Port);

        // Assert
        await handshake.ShouldThrow<HttpRequestException>();
    }

    [Fact]
    public async Task A_certificate_that_is_not_for_the_address_is_refused()
    {
        // Arrange
        using var pki = new EndpointPki("fixture-root", Now);
        using var server = new HttpsEndpoint(pki.Issue(Now.AddDays(-1), Now.AddDays(40), "other.example.test"), "service ready");
        using var directory = new TemporaryDirectory();
        using var trust = await ApplianceTlsExercise.Open(directory, pki.AuthorityPem);

        // Act
        var handshake = ApplianceTlsExercise.Handshake(trust, server.Port);

        // Assert
        await handshake.ShouldThrow<HttpRequestException>();
    }

    [Fact]
    public async Task An_expired_certificate_is_refused()
    {
        // Arrange
        using var pki = new EndpointPki("fixture-root", Now);
        using var server = new HttpsEndpoint(pki.Issue(Now.AddDays(-30), Now.AddDays(-1), "127.0.0.1"), "service ready");
        using var directory = new TemporaryDirectory();
        using var trust = await ApplianceTlsExercise.Open(directory, pki.AuthorityPem);

        // Act
        var handshake = ApplianceTlsExercise.Handshake(trust, server.Port);

        // Assert
        await handshake.ShouldThrow<HttpRequestException>();
    }

    [Fact]
    public async Task A_certificate_that_is_not_valid_for_server_authentication_is_refused()
    {
        // Arrange
        using var pki = new EndpointPki("fixture-root", Now);
        using var server = new HttpsEndpoint(pki.IssueForClientAuthentication(Now.AddDays(-1), Now.AddDays(40), "127.0.0.1"), "service ready");
        using var directory = new TemporaryDirectory();
        using var trust = await ApplianceTlsExercise.Open(directory, pki.AuthorityPem);

        // Act
        var handshake = ApplianceTlsExercise.Handshake(trust, server.Port);

        // Assert
        await handshake.ShouldThrow<HttpRequestException>();
    }

    [Fact]
    public async Task An_empty_bundle_is_refused_with_the_reason()
    {
        // Arrange
        using var directory = new TemporaryDirectory();
        var path = Path.Join(directory.Path, "empty.pem");
        await File.WriteAllTextAsync(path, "unrelated", TestContext.Current.CancellationToken);

        // Act
        Action open = () => ApplianceCertificateTrust.Open(path);

        // Assert
        open.ShouldThrow<InvalidDataException>().Message.ShouldBe("The configured CA bundle contains no trust anchors.");
    }

    [Fact]
    public void Without_a_bundle_the_platform_trust_store_applies_and_no_handler_is_created()
    {
        // Act
        using var trust = ApplianceCertificateTrust.Open(null);

        // Assert
        trust.Invoker.ShouldBeNull();
    }
}
