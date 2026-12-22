using System.Net;
using System.Text.Json.Nodes;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Proves the exact requests of the identity-provider recovery check: what each stage is sent, what the code exchange carries, what is not sent, and the text of each verdict.</summary>
public sealed class RecoveryAuthentikRequestTests
{
    private const string Pass = "OK tester signed in with password and authenticator code; the session identifies it";

    [Fact]
    public async Task The_healthy_run_prints_exactly_these_verdicts()
    {
        // Arrange
        using var f = new RecoveryFixture();

        // Act
        var result = await f.Run("authentik");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(0, result.Output);
        result.Output.Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(static line => line.TrimEnd()).ToArray().ShouldBe([
            Pass,
            "OK discovery of app-one: issuer and token endpoint are this origin's",
            "OK app-one authorization: a code was returned to the registered callback with the original state",
            "OK token exchange: client-one received an access token and an ID token bound to this request",
            "OK user info: the access token names tester and the same subject as the ID token",
            "OK forward authentication: https://app.test/ admits tester",
            "OK the session that this check opened was ended"]);
    }

    [Fact]
    public async Task Each_flow_stage_is_sent_exactly_its_own_fields_with_the_flow_token_and_no_other_cookie_than_the_jar()
    {
        // Arrange
        using var f = new RecoveryFixture();
        var authentikRun = await f.Run("authentik");
        authentikRun.ShouldNotLeakSecrets();

        // Act
        var gets = f.Authentik.Captured;

        // Assert
        gets[0].Uri.AbsoluteUri.ShouldBe("https://auth.test/flows/-/default/authentication/");
        gets[0].Header("Cookie").ShouldBeNull();
        gets.Where(static request => request.Uri.AbsolutePath != "/application/o/token/" && request.Header("Accept") != "application/json").Select(static request => request.Uri.AbsoluteUri).ToArray().ShouldBeEmpty();
        gets.Where(static request => request.Header("User-Agent") != "inventory-recovery-verify/1").Select(static request => request.Uri.AbsoluteUri).ToArray().ShouldBeEmpty();
        var posts = gets.Where(static request => request.Method == "POST" && request.Uri.AbsolutePath.StartsWith("/api/v3/flows/executor/default-authentication", StringComparison.Ordinal)).ToArray();
        posts.Select(static post => post.Uri.PathAndQuery).Distinct().ShouldHaveSingleItem().ShouldBe("/api/v3/flows/executor/default-authentication-flow/?query=next%3D%252F");
        posts.Select(static post => JsonNode.Parse(post.Body)!.ToJsonString()).ToArray().ShouldBe([
            """{"component":"ak-stage-identification","uid_field":"tester"}""",
            $$"""{"component":"ak-stage-password","password":"{{FakeRecoveryAuthentik.Password}}"}""",
            $$"""{"component":"ak-stage-authenticator-validate","code":"{{RecoveryTotp.Code(FakeRecoveryAuthentik.TotpSecret, new DateTimeOffset(2026, 1, 1, 12, 0, 0, TimeSpan.Zero))}}"}"""]);
        posts.All(static post => post.Header("X-authentik-CSRF") == "csrf-value" && post.Header("Content-Type") == "application/json; charset=utf-8").ShouldBeTrue();
        posts[0].Header("Cookie").ShouldBe("authentik_csrf=csrf-value");
    }

    [Fact]
    public async Task The_authorization_request_names_the_client_the_callback_the_scopes_and_a_fresh_state_and_nonce()
    {
        // Arrange
        using var f = new RecoveryFixture();
        var authentikRun = await f.Run("authentik");
        authentikRun.ShouldNotLeakSecrets();

        // Act
        var authorize = f.Authentik.Captured.Where(static request => request.Uri.AbsolutePath == "/application/o/authorize/").ShouldHaveSingleItem();

        // Assert
        authorize.Method.ShouldBe("GET");
        var query = AuthentikAuthorization.Parameters(authorize.Uri.Query);
        query.Where(static pair => pair.Key is not ("state" or "nonce")).OrderBy(static pair => pair.Key, StringComparer.Ordinal).Select(static pair => $"{pair.Key}={pair.Value}").ToArray().ShouldBe([
            "client_id=client-one", "redirect_uri=https://app.test/callback", "response_type=code", "scope=openid profile email"]);
        query["state"].Length.ShouldBe(48);
        query["nonce"].Length.ShouldBe(48);
        query["state"].ShouldNotBe(query["nonce"]);
        var provider = f.Authentik.Captured.Where(static request => request.Uri.AbsolutePath == "/api/v3/flows/executor/default-provider-authorization-implicit-consent/" && request.Method == "GET").ShouldHaveSingleItem();
        provider.Uri.Query.ShouldBe("?query=" + Uri.EscapeDataString(authorize.Uri.Query.TrimStart('?')));
    }

    [Fact]
    public async Task The_code_exchange_is_a_cookie_free_form_post_with_the_client_secret_and_user_info_uses_the_bearer_token()
    {
        // Arrange
        using var f = new RecoveryFixture();
        var authentikRun = await f.Run("authentik");
        authentikRun.ShouldNotLeakSecrets();

        // Act
        var token = f.Authentik.Captured.Where(static request => request.Uri.AbsolutePath == "/application/o/token/").ShouldHaveSingleItem();

        // Assert
        token.Method.ShouldBe("POST");
        token.Header("Cookie").ShouldBeNull();
        token.Header("Content-Type").ShouldBe("application/x-www-form-urlencoded");
        token.Form().OrderBy(static pair => pair.Key, StringComparer.Ordinal).Select(static pair => $"{pair.Key}={pair.Value}").ToArray().ShouldBe([
            "client_id=client-one", "client_secret=cs-value", "code=code-value", "grant_type=authorization_code", "redirect_uri=https://app.test/callback"]);
        var info = f.Authentik.Captured.Where(static request => request.Uri.AbsolutePath == "/application/o/userinfo/").ShouldHaveSingleItem();
        (info.Method, info.Header("Authorization")).ShouldBe(("GET", "Bearer access-value"));
        f.Authentik.Captured.Where(static request => request.Uri.AbsolutePath.EndsWith("well-known/openid-configuration", StringComparison.Ordinal)).ShouldHaveSingleItem().Uri.AbsoluteUri.ShouldBe("https://auth.test/application/o/app-one/.well-known/openid-configuration");
    }

    [Fact]
    public async Task Forward_authentication_presents_the_protected_origin_as_the_proxy_does()
    {
        // Arrange
        using var f = new RecoveryFixture();
        var authentikRun = await f.Run("authentik");
        authentikRun.ShouldNotLeakSecrets();

        // Act
        var forward = f.Authentik.Captured.Where(static request => request.Uri.AbsolutePath == "/outpost.goauthentik.io/auth/caddy").ShouldHaveSingleItem();

        // Assert
        forward.Method.ShouldBe("GET");
        new[] { forward.Header("X-Forwarded-Uri"), forward.Header("X-Forwarded-Host"), forward.Header("X-Forwarded-Proto"), forward.Header("X-Forwarded-Method") }.ShouldBe(["https://app.test/", "app.test", "https", "GET"]);
        forward.Header("Cookie").ShouldNotBeNull().ShouldContain("authentik_session=session-value", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(200, "tester", true, null)]
    [InlineData(299, "tester", true, null)]
    [InlineData(204, "intruder", false, " but did not name the signed-in identity")]
    [InlineData(200, null, false, " but did not name the signed-in identity")]
    [InlineData(300, "tester", false, "")]
    [InlineData(199, "tester", false, "")]
    [InlineData(401, "tester", false, "")]
    public async Task Forward_authentication_admits_only_a_two_hundred_class_answer_that_names_the_identity(int status, string? user, bool admitted, string? suffix)
    {
        // Arrange
        using var f = new RecoveryFixture();
        f.Authentik.ForwardStatus = (HttpStatusCode)status;
        f.Authentik.ForwardUser = user;

        // Act
        var result = await f.Run("authentik");

        // Assert
        result.ShouldNotLeakSecrets();
        if (admitted)
        {
            result.Output.ShouldContain("OK forward authentication: https://app.test/ admits tester", StringComparison.Ordinal);
            return;
        }

        result.ShouldFailVerificationReporting($"FAIL forward authentication for https://app.test/ answered HTTP {status}{suffix}\n");
    }

    [Fact]
    public async Task Forward_authentication_is_not_asked_when_an_earlier_proof_failed()
    {
        // Arrange
        using var f = new RecoveryFixture();
        f.Authentik.UserInfoUser = "someone-else";

        // Act
        var result = await f.Run("authentik");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(1);
        f.Authentik.Requests.ShouldNotContain(static request => request.Path == "/outpost.goauthentik.io/auth/caddy");
    }

    [Theory]
    [InlineData("username: tester", "username: nobody", "identification")]
    [InlineData("password", "wrong-password", "password")]
    [InlineData("totp", "AAAAAAAAAAAAAAAA", "second factor")]
    public async Task A_refused_credential_names_the_stage_that_refused_it(string key, string value, string stage)
    {
        // Arrange
        ArgumentNullException.ThrowIfNull(key);
        using var f = new RecoveryFixture();
        var declaration = RecoveryFixture.Declaration;
        if (key.StartsWith("username", StringComparison.Ordinal))
        {
            declaration = declaration.Replace(key, value, StringComparison.Ordinal);
        }
        else
        {
            f.Secrets[key == "password" ? "TEST_PASSWORD_REF" : "TEST_TOTP_REF"] = value;
        }

        // Act
        var result = await f.Run("authentik", declaration);

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldFailVerificationReporting($"FAIL authentik refused the {(key.StartsWith("username", StringComparison.Ordinal) ? "nobody" : "tester")} credential in the flow ({stage} stage)");
    }

    [Fact]
    public async Task A_flow_that_asks_for_the_authenticator_twice_is_answered_twice_and_still_proves_the_second_factor()
    {
        // Arrange
        using var f = new RecoveryFixture();
        f.Authentik.RepeatSecondStage = true;

        // Act
        var result = await f.Run("authentik");

        // Assert
        result.ShouldNotLeakSecrets();
        result.Output.ShouldContain(Pass, StringComparison.Ordinal);
        f.Authentik.Captured.Count(static request => request.Method == "POST" && request.Body.Contains("ak-stage-authenticator-validate", StringComparison.Ordinal)).ShouldBe(2);
    }

    [Fact]
    public async Task A_challenge_with_empty_response_errors_is_answered_and_a_challenge_without_a_component_is_refused_by_name()
    {
        // Arrange
        using var f = new RecoveryFixture();
        f.Authentik.ExecutorBody = """{"component":"ak-stage-password","response_errors":{}}""";

        // Act
        var result = await f.Run("authentik");

        // Assert
        result.ShouldNotLeakSecrets();
        f.Authentik.Posts.ShouldBe(1);
        result.Output.ShouldContain("(password stage)", StringComparison.Ordinal);
        using var other = new RecoveryFixture();
        other.Authentik.ExecutorBody = "{}";
        var authentikRun = await other.Run("authentik");
        authentikRun.ShouldNotLeakSecrets();
        authentikRun.Output.ShouldContain("FAIL the flow asks for '', a stage this check never answers: it enrolls no device, grants nothing and spends no printed code", StringComparison.Ordinal);
        other.Authentik.Posts.ShouldBe(0);
    }

    [Fact]
    public async Task An_executor_answer_that_is_not_JSON_is_unproven_as_not_a_challenge()
    {
        // Arrange
        using var f = new RecoveryFixture();
        f.Authentik.ExecutorBody = "<html>";

        // Act, Assert
        var authentikRun = await f.Run("authentik");
        authentikRun.ShouldNotLeakSecrets();
        authentikRun.Output.ShouldContain("UNPROVEN the flow executor answered HTTP 200, not a challenge", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("""{"issuer":5}""")]
    [InlineData("""{"issuer":"https://auth.test/application/o/app-one/","token_endpoint":7}""")]
    public async Task A_discovery_document_of_the_wrong_shape_is_unproven_not_rejected(string body)
    {
        // Arrange
        using var f = new RecoveryFixture();
        f.Authentik.DiscoveryBody = body;

        // Act
        var result = await f.Run("authentik");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldBeUnprovenReporting("UNPROVEN an answer did not have the shape that the flow, the discovery document or a token must have\n");
    }

    [Fact]
    public async Task An_ID_token_that_is_not_JSON_is_not_bound()
    {
        // Arrange
        using var f = new RecoveryFixture();
        f.Authentik.IdToken = "badjson";

        // Act, Assert
        var authentikRun = await f.Run("authentik");
        authentikRun.ShouldNotLeakSecrets();
        authentikRun.Output.ShouldContain("FAIL the ID token of client-one is not bound to this request: its nonce, expiry, audience, authorized party or issuer differ", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Silence_at_any_point_is_never_a_rejection_and_never_a_pass_after_it()
    {
        // Arrange
        int total;
        using (var healthy = new RecoveryFixture())
        {
            var healthyRun = await healthy.Run("authentik");
            healthyRun.ShouldNotLeakSecrets();
            total = healthy.Authentik.Requests.Count;
        }

        // Act
        for (var silentFrom = 1; silentFrom < total; silentFrom++)
        {
            using var f = new RecoveryFixture();
            f.Authentik.DownAfter = silentFrom;
            var result = await f.Run("authentik");
            result.ShouldNotLeakSecrets();
            result.ExitCode.ShouldBe(2, $"silent from request {silentFrom + 1}: {result.Output}");
            var lines = result.Output.Split('\n', StringSplitOptions.RemoveEmptyEntries);
            lines.Any(static line => line.StartsWith("FAIL", StringComparison.Ordinal)).ShouldBeFalse($"silent from request {silentFrom + 1}: {result.Output}");
        }
    }

    [Fact]
    public async Task Silence_at_the_provider_flow_is_unproven_with_its_own_text()
    {
        // Arrange
        int index;
        using (var healthy = new RecoveryFixture())
        {
            var healthyRun = await healthy.Run("authentik");
            healthyRun.ShouldNotLeakSecrets();
            index = healthy.Authentik.Requests.FindIndex(static request => request.Path == "/api/v3/flows/executor/default-provider-authorization-implicit-consent/");
        }

        using var f = new RecoveryFixture();
        f.Authentik.DownAfter = index;

        // Act, Assert
        var authentikRun = await f.Run("authentik");
        authentikRun.ShouldNotLeakSecrets();
        authentikRun.Output.ShouldContain("UNPROVEN the provider flow of app-one gave no answer within the deadline, or the connection failed\n", StringComparison.Ordinal);
    }
}
