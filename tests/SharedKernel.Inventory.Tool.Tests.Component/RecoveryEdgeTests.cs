using System.Net;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Proves the unusual answers that a recovered service can give: a flow that wanders, a token that is not bound to the request, a redirect that leaves the origin and a vault that cannot be read.</summary>
public sealed class RecoveryEdgeTests
{
    [Theory]
    [InlineData("array", true)]
    [InlineData("garbage", false)]
    [InlineData("base64", false)]
    [InlineData("noexp", false)]
    [InlineData("expired", false)]
    [InlineData("azp", false)]
    [InlineData("issuer", false)]
    [InlineData("audother", false)]
    [InlineData("audtwo", false)]
    [InlineData("audnum", false)]
    public async Task An_ID_token_is_accepted_only_when_every_claim_binds_it_to_this_request(string shape, bool accepted)
    {
        // Arrange
        using var f = new RecoveryFixture();
        f.Authentik.IdToken = shape;

        // Act
        var result = await f.Run("authentik");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(accepted ? 0 : 1, result.Output);
        if (!accepted)
        {
            result.Output.ShouldContain("FAIL the ID token of client-one is not bound to this request", StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task A_provider_flow_that_redirects_through_a_second_executor_is_followed_to_the_callback()
    {
        // Arrange
        using var f = new RecoveryFixture();
        f.Authentik.ProviderFlow = "chain";

        // Act
        var result = await f.Run("authentik");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(0, result.Output);
        f.Authentik.Requests.ShouldContain(("GET", "/api/v3/flows/executor/second-executor/"));
    }

    [Theory]
    [InlineData("html")]
    [InlineData("elsewhere")]
    public async Task A_provider_flow_that_does_not_end_at_the_callback_is_rejected(string flow)
    {
        // Arrange
        using var f = new RecoveryFixture();
        f.Authentik.ProviderFlow = flow;

        // Act
        var result = await f.Run("authentik");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldFailVerificationReporting("FAIL ");
        result.Output.ShouldNotContain("OK token exchange", StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_authorization_endpoint_that_does_not_redirect_and_a_discovery_page_that_is_not_JSON_are_rejected()
    {
        // Arrange
        using var f = new RecoveryFixture();
        f.Authentik.AuthorizeStatus = HttpStatusCode.InternalServerError;

        // Act, Assert
        var authentikRun = await f.Run("authentik");
        authentikRun.ShouldNotLeakSecrets();
        authentikRun.Output.ShouldContain("FAIL app-one authorization did not redirect (HTTP 500)", StringComparison.Ordinal);
        f.Authentik.AuthorizeStatus = null;
        f.Authentik.DiscoveryIsHtml = true;
        var secondAuthentikRun = await f.Run("authentik");
        secondAuthentikRun.ShouldNotLeakSecrets();
        secondAuthentikRun.Output.ShouldContain("FAIL the discovery document is not this origin's", StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_identification_stage_that_also_asks_for_the_password_is_answered_in_one_step()
    {
        // Arrange
        using var f = new RecoveryFixture();
        f.Authentik.Combined = true;

        // Act
        var result = await f.Run("authentik");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(0, result.Output);
    }

    [Fact]
    public async Task A_flow_that_asks_for_a_stage_that_is_never_answered_is_rejected_without_a_post_of_it()
    {
        // Arrange
        using var f = new RecoveryFixture();
        f.Authentik.UnknownStage = true;

        // Act
        var result = await f.Run("authentik");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldFailVerificationReporting("a stage this check never answers: it enrolls no device, grants nothing and spends no printed code");
        f.Authentik.Posts.ShouldBe(0);
    }

    [Fact]
    public async Task A_flow_that_starts_over_is_unproven_and_sends_no_credential_twice()
    {
        // Arrange
        using var f = new RecoveryFixture();
        f.Authentik.Endless = true;

        // Act
        var result = await f.Run("authentik");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldBeUnprovenReporting("UNPROVEN authentik asked for the account again instead of advancing past tester");
        f.Authentik.Posts.ShouldBe(1);
    }

    [Fact]
    public async Task A_flow_that_answers_an_error_page_or_a_redirect_inside_the_origin_is_judged_by_what_it_proved()
    {
        // Arrange
        using var f = new RecoveryFixture();
        f.Authentik.FlowStatus = HttpStatusCode.InternalServerError;

        // Act, Assert
        var authentikRun = await f.Run("authentik");
        authentikRun.ShouldNotLeakSecrets();
        authentikRun.Output.ShouldContain("UNPROVEN the flow executor answered HTTP 500, not a challenge", StringComparison.Ordinal);
        f.Authentik.FlowStatus = null;
        f.Authentik.FlowRedirect = "/if/flow/elsewhere-inside/";
        var secondAuthentikRun = await f.Run("authentik");
        secondAuthentikRun.ShouldNotLeakSecrets();
        secondAuthentikRun.Output.ShouldContain("FAIL the flow completed without a password, so the identity's password was never proven", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_flow_that_redirects_to_another_executor_is_followed()
    {
        // Arrange
        using var f = new RecoveryFixture();
        f.Authentik.FlowRedirect = "/api/v3/flows/executor/default-authentication-flow/";
        f.Authentik.FlowStatus = null;

        // Act
        var result = await f.Run("authentik");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(2);
        f.Authentik.Requests.Count(static request => request.Path == "/api/v3/flows/executor/default-authentication-flow/").ShouldBeGreaterThan(1);
    }

    [Fact]
    public async Task A_redirect_that_leaves_the_declared_origin_is_never_requested_and_is_unproven()
    {
        // Arrange
        using var f = new RecoveryFixture();
        f.Authentik.FlowRedirect = "https://elsewhere.test/steal";

        // Act
        var result = await f.Run("authentik");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldBeUnprovenReporting("UNPROVEN A request would have left the declared origin.");
        result.Output.ShouldNotContain("OK ", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_server_that_stops_answering_in_the_middle_of_the_flow_is_unproven()
    {
        // Arrange
        using var f = new RecoveryFixture();
        f.Authentik.DownAfter = 3;

        // Act
        var result = await f.Run("authentik");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldBeUnprovenReporting("UNPROVEN tester was not signed in: the flow executor gave no answer within the deadline");
    }

    [Fact]
    public async Task Forward_authentication_that_does_not_answer_is_unproven_and_an_invalidation_that_leaves_the_origin_is_reported()
    {
        // Arrange
        using var f = new RecoveryFixture();
        f.Authentik.ForwardDown = true;

        // Act, Assert
        var authentikRun = await f.Run("authentik");
        authentikRun.ShouldNotLeakSecrets();
        authentikRun.Output.ShouldContain("UNPROVEN forward authentication for https://app.test/: no answer within the deadline", StringComparison.Ordinal);
        f.Authentik.ForwardDown = false;
        f.Authentik.InvalidationPath = "https://elsewhere.test/out";
        var secondAuthentikRun = await f.Run("authentik");
        secondAuthentikRun.ShouldNotLeakSecrets();
        secondAuthentikRun.Output.ShouldContain("UNPROVEN A request would have left the declared origin.", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_vault_whose_profile_has_the_wrong_shape_is_unproven()
    {
        // Arrange
        using var f = new RecoveryFixture();
        f.Vault.ProfileEmailIsNumber = true;

        // Act, Assert
        var vaultwardenRun = await f.Run("vaultwarden");
        vaultwardenRun.ShouldNotLeakSecrets();
        vaultwardenRun.Output.ShouldContain("UNPROVEN an answer did not have the shape that a vault answer must have", StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_attachment_listed_on_the_published_name_is_fetched_from_the_declared_origin_only()
    {
        // Arrange
        using var f = new RecoveryFixture();
        f.Vault.AttachmentOrigin = "https://published.example.test";

        // Act
        var result = await f.Run("vaultwarden");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(0, result.Output);
        f.Vault.Requests.Where(static request => request.Path.StartsWith("/attachments/", StringComparison.Ordinal)).ShouldHaveSingleItem();
    }

    [Fact]
    public async Task An_attachment_listed_with_another_path_is_rejected_and_never_requested()
    {
        // Arrange
        using var f = new RecoveryFixture();
        f.Vault.AttachmentPath = "/internal/secrets";

        // Act
        var result = await f.Run("vaultwarden");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldFailVerificationReporting("FAIL the declared attachment is listed with an address that is not its own download path");
        f.Vault.Requests.ShouldNotContain(static request => request.Path == "/internal/secrets");
    }

    [Fact]
    public async Task An_attachment_over_the_read_limit_is_unproven_not_compared()
    {
        // Arrange
        using var f = new RecoveryFixture();
        f.Vault.AttachmentIsHuge = true;

        // Act
        var result = await f.Run("vaultwarden");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldBeUnprovenReporting("UNPROVEN the declared attachment is larger than the 1 MiB that this check reads, so its digest was not compared");
    }

    [Fact]
    public async Task An_item_with_plain_notes_is_rejected()
    {
        // Arrange
        using var f = new RecoveryFixture();
        f.Vault.Notes = "plain notes";
        f.Vault.Key = null;

        // Act, Assert
        var vaultwardenRun = await f.Run("vaultwarden");
        vaultwardenRun.ShouldNotLeakSecrets();
        vaultwardenRun.Output.ShouldContain("its name, notes or key is not a well-formed encrypted string", StringComparison.Ordinal);
    }

    [Fact]
    public void The_refusal_and_the_mismatch_have_the_three_conventional_constructors()
    {
        // Act, Assert
        new RecoveryRefusal().Message.ShouldNotBeEmpty();
        new ReadbackMismatchException().Message.ShouldNotBeEmpty();
        new ReadbackMismatchException("differs", new IOException()).InnerException.ShouldBeOfType<IOException>();
        new RecoveryRefusal("fixed").Message.ShouldBe("fixed");
        new RecoveryRefusal("fixed", new InvalidOperationException("inner")).InnerException.ShouldNotBeNull();
    }

    [Fact]
    public void The_transport_of_a_pinned_origin_opens_and_disposes()
    {
        // Arrange
        using var pinned = RecoveryTransport.Open(new Uri("https://auth.test"), IPAddress.Loopback);

        // Act
        using var resolved = RecoveryTransport.Open(new Uri("https://auth.test"), null);

        // Assert
        pinned.ShouldNotBeSameAs(resolved);
    }
}
