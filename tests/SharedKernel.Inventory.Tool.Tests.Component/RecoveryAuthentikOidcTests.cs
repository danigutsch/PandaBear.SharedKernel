using System.Net;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Proves how the authorization, the provider flow and the token exchange are followed: which redirects are walked, which are never requested, and what each refusal says.</summary>
public sealed class RecoveryAuthentikOidcTests
{
    private const string NotEnded = "FAIL app-one authorization did not end in a code at the registered callback with the original state";
    private const string Consent = "FAIL the provider flow of app-one asks for consent, enrollment or another step that this check never grants";

    [Theory]
    [InlineData(302)]
    [InlineData(303)]
    public async Task Both_redirect_statuses_start_the_provider_flow(int status)
    {
        // Arrange
        using var f = new RecoveryFixture();
        f.Authentik.AuthorizeRedirectCode = (HttpStatusCode)status;

        // Act, Assert
        var outcome = await f.Run("authentik");
        outcome.ShouldNotLeakSecrets();
        outcome.ExitCode.ShouldBe(0);
    }

    [Theory]
    [InlineData(200, false)]
    [InlineData(302, true)]
    [InlineData(301, false)]
    public async Task An_authorization_answer_that_is_not_a_redirect_with_a_location_is_rejected_whatever_else_it_carries(int status, bool withoutLocation)
    {
        // Arrange
        using var f = new RecoveryFixture();
        f.Authentik.AuthorizeRedirectCode = (HttpStatusCode)status;
        f.Authentik.AuthorizeNoLocation = withoutLocation;

        // Act
        var result = await f.Run("authentik");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldFailVerificationReporting($"FAIL app-one authorization did not redirect (HTTP {status})");
    }

    [Theory]
    [InlineData(8, true)]
    [InlineData(9, false)]
    [InlineData(12, false)]
    public async Task The_provider_flow_is_walked_for_at_most_ten_executor_reads(int hops, bool completes)
    {
        // Arrange
        using var f = new RecoveryFixture();
        f.Authentik.ProviderFlow = "chain";
        f.Authentik.ChainHops = hops;

        // Act
        var result = await f.Run("authentik");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(completes ? 0 : 1, result.Output);
        if (!completes)
        {
            result.Output.ShouldContain(Consent, StringComparison.Ordinal);
            f.Authentik.Requests.Count(static request => request.Path.StartsWith("/api/v3/flows/executor/hop-", StringComparison.Ordinal) || request.Path.Contains("second-executor", StringComparison.Ordinal)).ShouldBeLessThan(10);
        }
    }

    [Fact]
    public async Task A_redirect_to_another_origin_or_to_a_path_that_is_not_an_executor_is_never_requested()
    {
        // Arrange
        using var foreign = new RecoveryFixture();
        foreign.Authentik.ProviderFlow = "foreign";

        // Act, Assert
        var foreignRun = await foreign.Run("authentik");
        foreignRun.ShouldNotLeakSecrets();
        foreignRun.Output.ShouldContain(NotEnded, StringComparison.Ordinal);
        foreign.Authentik.Requests.ShouldNotContain(static request => request.Path == "/api/v3/flows/executor/x/");
        using var own = new RecoveryFixture();
        own.Authentik.ProviderFlow = "ownother";
        var ownRun = await own.Run("authentik");
        ownRun.ShouldNotLeakSecrets();
        ownRun.Output.ShouldContain(NotEnded, StringComparison.Ordinal);
        own.Authentik.Requests.ShouldNotContain(static request => request.Path == "/somewhere/");
    }

    [Fact]
    public async Task A_redirect_challenge_with_empty_errors_is_followed()
    {
        // Arrange
        using var f = new RecoveryFixture();
        f.Authentik.ProviderFlow = "emptyerrors";

        // Act, Assert
        var outcome = await f.Run("authentik");
        outcome.ShouldNotLeakSecrets();
        outcome.ExitCode.ShouldBe(0);
    }

    [Theory]
    [InlineData("errors")]
    [InlineData("noto")]
    [InlineData("status500")]
    [InlineData("html")]
    public async Task A_redirect_challenge_with_errors_or_no_target_or_a_failing_status_is_refused(string flow)
    {
        // Arrange
        ArgumentNullException.ThrowIfNull(flow);
        using var f = new RecoveryFixture();
        f.Authentik.ProviderFlow = flow;

        // Act
        var result = await f.Run("authentik");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldFailVerificationReporting(Consent);
    }

    [Fact]
    public async Task A_refusal_at_the_callback_names_the_providers_error_and_only_that()
    {
        // Arrange
        using var f = new RecoveryFixture();
        f.Authentik.CallbackQuery = "error=access_denied&state={state}&code=code-value";

        // Act, Assert
        var denied = await f.Run("authentik");
        denied.ShouldNotLeakSecrets();
        denied.Output.ShouldContain(NotEnded + " (access_denied)\n", StringComparison.Ordinal);
        using var plain = new RecoveryFixture();
        plain.Authentik.CallbackQuery = "state={state}";
        var plainRun = await plain.Run("authentik");
        plainRun.ShouldNotLeakSecrets();
        plainRun.Output.ShouldContain(NotEnded + "\n", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_token_answer_with_a_failing_status_is_rejected_even_when_its_body_looks_valid()
    {
        // Arrange
        using var f = new RecoveryFixture();
        f.Authentik.TokenBody = """{"access_token":"x","id_token":"y"}""";
        f.Authentik.TokenStatus = HttpStatusCode.InternalServerError;

        // Act, Assert
        var outcome = await f.Run("authentik");
        outcome.ShouldNotLeakSecrets();
        outcome.Output.ShouldContain("FAIL the token request of client-one issued no access token and ID token (HTTP 500)\n", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_user_info_answer_with_a_failing_status_is_rejected_even_when_its_body_names_the_identity()
    {
        // Arrange
        using var f = new RecoveryFixture();
        f.Authentik.UserInfoStatus = HttpStatusCode.ServiceUnavailable;

        // Act, Assert
        var outcome = await f.Run("authentik");
        outcome.ShouldNotLeakSecrets();
        outcome.Output.ShouldContain("FAIL the user-info answer does not name the signed-in identity and the ID token's subject (HTTP 503)\n", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("https://auth.test/application/o/app-one/", true)]
    [InlineData("https://auth.test/other/path/", true)]
    [InlineData("http://auth.test/application/o/app-one/", false)]
    [InlineData("https://auth.test:8443/application/o/app-one/", false)]
    [InlineData("https://other.test/application/o/app-one/", false)]
    public async Task The_issuer_must_be_on_the_declared_origin_and_the_ID_token_must_carry_that_same_issuer(string issuer, bool accepted)
    {
        // Arrange
        using var f = new RecoveryFixture();
        f.Authentik.Issuer = issuer;

        // Act
        var result = await f.Run("authentik");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(accepted ? 0 : 1, result.Output);
        if (!accepted)
        {
            result.Output.ShouldContain("FAIL the discovery document is not this origin's, with its own issuer and token endpoint (HTTP 200)", StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task An_ID_token_issued_by_another_issuer_than_the_discovered_one_is_not_bound()
    {
        // Arrange
        using var f = new RecoveryFixture();
        f.Authentik.IdToken = "issuer";

        // Act, Assert
        var outcome = await f.Run("authentik");
        outcome.ShouldNotLeakSecrets();
        outcome.Output.ShouldContain("FAIL the ID token of client-one is not bound to this request: its nonce, expiry, audience, authorized party or issuer differ", StringComparison.Ordinal);
    }
}
