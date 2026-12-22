using System.Net;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Proves that a minted token is kept only after it reads metrics and is refused Settings and Administration.</summary>
public sealed class MetricsTokenTests
{
    [Fact]
    public async Task Mint_creates_a_view_only_user_keeps_the_proven_token_in_an_owner_only_file_and_never_prints_it()
    {
        // Arrange
        using var fixture = new MetricsTokenFixture();

        // Act
        var result = await fixture.Mint();

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldSucceed();
        result.Output.ShouldContain("written to the output file", StringComparison.Ordinal);
        var token = fixture.Server.Tokens.ShouldHaveSingleItem();
        token.Value.ShouldBe("metrics");
        var written = await File.ReadAllTextAsync(fixture.Output, TestContext.Current.CancellationToken);
        written.ShouldBe(token.Key);
        fixture.Server.Permissions["Dashboard"].ShouldBe("metrics|true|false|false");
        fixture.Server.Users.ShouldContain("metrics");
        fixture.Server.Requests.Where(request => request.Url.Contains("fixture", StringComparison.Ordinal)).ShouldBeEmpty();
        fixture.Server.Requests.Where(request => request.Path == "user/createToken").ShouldHaveSingleItem().Bearer.ShouldBeNull();
        fixture.Server.Requests[^1].Path.ShouldBe("user/logout");
        if (!OperatingSystem.IsWindows())
        {
            File.GetUnixFileMode(fixture.Output).ShouldBe(UnixFileMode.UserRead | UnixFileMode.UserWrite);
        }
    }

    [Theory]
    [InlineData("cannot_read_metrics", "cannot read the metrics endpoint")]
    [InlineData("reaches_administration", "Settings or Administration")]
    public async Task A_token_that_fails_either_half_of_the_proof_is_revoked_and_discarded(string flaw, string reason)
    {
        // Arrange
        using var fixture = new MetricsTokenFixture();
        fixture.Server.MayReadMetrics = flaw != "cannot_read_metrics";
        fixture.Server.MayReadAdministration = flaw == "reaches_administration";

        // Act
        var result = await fixture.Mint();

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldFail(1, reason);
        result.Error.ShouldContain("revoked", StringComparison.Ordinal);
        fixture.Server.ShouldHaveNoMintedAccount();
        File.Exists(fixture.Output).ShouldBeFalse();
    }

    [Fact]
    public async Task A_failed_mint_can_be_retried_after_the_flaw_is_fixed()
    {
        // Arrange
        using var fixture = new MetricsTokenFixture();
        fixture.Server.MayReadAdministration = true;

        var failed = await fixture.Mint();
        failed.ShouldNotLeakSecrets();
        fixture.Server.MayReadAdministration = false;

        // Act
        var retried = await fixture.Mint();

        // Assert
        retried.ShouldNotLeakSecrets();
        failed.ExitCode.ShouldBe(1);
        retried.ShouldSucceed();
        fixture.Server.Tokens.ShouldHaveSingleItem();
    }

    [Theory]
    [InlineData("""{"status":"error","errorMessage":"Something unexpected happened."}""")]
    [InlineData("""{"status":"error"}""")]
    [InlineData("""{"status":"invalid-token"}""")]
    [InlineData("not json")]
    [InlineData("""["not","an","object"]""")]
    public async Task An_unrecognised_probe_answer_is_not_read_as_a_refusal(string body)
    {
        // Arrange
        using var fixture = new MetricsTokenFixture();
        fixture.Server.PrivilegedBody = body;

        // Act
        var result = await fixture.Mint();

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldFail(2, "did not complete");
        fixture.Server.ShouldHaveNoMintedAccount();
        File.Exists(fixture.Output).ShouldBeFalse();
    }

    [Fact]
    public async Task An_authorization_status_is_a_refusal_when_the_other_endpoint_also_refuses()
    {
        // Arrange
        using var fixture = new MetricsTokenFixture();
        fixture.Server.PrivilegedBody = """{"status":"error","errorMessage":"Access was denied."}""";
        fixture.Server.Overrides["settings/get"] = (HttpStatusCode.Forbidden, "");

        // Act
        var result = await fixture.Mint();

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldSucceed();
    }

    [Theory]
    [InlineData("{\"status\":\"invalid-token\"}")]
    [InlineData("")]
    public async Task A_metrics_body_that_is_an_error_envelope_or_empty_is_not_a_read(string body)
    {
        // Arrange
        using var fixture = new MetricsTokenFixture();
        fixture.Server.MetricsBody = body;

        // Act
        var result = await fixture.Mint();

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldFail(1, "cannot read the metrics endpoint");
        fixture.Server.Tokens.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_server_error_on_the_metrics_endpoint_is_not_a_read()
    {
        // Arrange
        using var fixture = new MetricsTokenFixture();
        fixture.Server.Overrides["dashboard/metrics/text"] = (HttpStatusCode.InternalServerError, "private upstream error");

        // Act
        var result = await fixture.Mint();

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(1);
        fixture.Server.ShouldHaveNoMintedAccount();
    }

    [Fact]
    public async Task A_user_that_already_exists_is_never_minted_for_and_nothing_is_written()
    {
        // Arrange
        using var fixture = new MetricsTokenFixture();
        fixture.Server.Users.Add("Metrics");

        // Act
        var result = await fixture.Mint();

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldFail(2, "Delete it in the administration console");
        fixture.Server.Writes.ShouldBe(["user/login"]);
        fixture.Server.Users.ShouldContain("Metrics");
        File.Exists(fixture.Output).ShouldBeFalse();
    }

    [Fact]
    public async Task An_existing_output_file_is_never_replaced_and_the_server_is_not_contacted()
    {
        // Arrange
        using var fixture = new MetricsTokenFixture();
        await File.WriteAllTextAsync(fixture.Output, "keep", TestContext.Current.CancellationToken);

        // Act
        var result = await fixture.Mint();

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(2);
        var kept = await File.ReadAllTextAsync(fixture.Output, TestContext.Current.CancellationToken);
        kept.ShouldBe("keep");
        fixture.Server.Requests.ShouldBeEmpty();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task An_unusable_output_location_stops_before_the_server_is_contacted(bool missingDirectory)
    {
        // Arrange
        using var fixture = new MetricsTokenFixture();

        // Act
        var result = await fixture.Mint(output: fixture.InDirectory(missingDirectory ? "missing/metrics.token" : ""));

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldBeRefusedBeforeAnyRequest(fixture.Server);
    }

    [Fact]
    public async Task A_wrong_credential_creates_nothing_and_a_retry_succeeds()
    {
        // Arrange
        using var fixture = new MetricsTokenFixture();

        var refused = await fixture.Mint(password: "wrong-password");
        refused.ShouldNotLeakSecrets();

        // Act
        var retried = await fixture.Mint();

        // Assert
        retried.ShouldNotLeakSecrets();
        refused.ShouldFail(2, "did not complete");
        retried.ShouldSucceed();
        fixture.Server.Requests.Count(request => request.Path == "admin/users/create").ShouldBe(1);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public async Task A_missing_administrator_credential_stops_before_the_first_request(string? password)
    {
        // Arrange
        using var fixture = new MetricsTokenFixture();

        // Act
        var result = await fixture.Mint(password: password);

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldBeRefusedBeforeAnyRequest(fixture.Server);
    }

    [Fact]
    public async Task An_incomplete_token_response_discards_the_user_that_the_run_created()
    {
        // Arrange
        using var fixture = new MetricsTokenFixture();
        fixture.Server.Overrides["user/createToken"] = (HttpStatusCode.OK, """{"status":"ok"}""");

        // Act
        var result = await fixture.Mint();

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(2);
        fixture.Server.Users.ShouldBe(["admin"]);
        fixture.Server.Requests.Select(request => request.Path).ShouldNotContain("admin/sessions/delete");
    }

    [Theory]
    [InlineData("admin/sessions/delete")]
    [InlineData("admin/users/delete")]
    public async Task An_incomplete_cleanup_is_reported_not_hidden(string failing)
    {
        // Arrange
        using var fixture = new MetricsTokenFixture();
        fixture.Server.MayReadAdministration = true;
        fixture.Server.Overrides[failing] = (HttpStatusCode.InternalServerError, "");

        // Act
        var result = await fixture.Mint();

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldFail(1, "Cleanup incomplete");
        result.Error.ShouldContain("'metrics'", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("""{"status":"ok","response":{}}""")]
    [InlineData("""{"status":"ok","response":{"users":"x"}}""")]
    public async Task An_incomplete_user_list_stops_the_mint_before_any_change(string body)
    {
        // Arrange
        using var fixture = new MetricsTokenFixture();
        fixture.Server.Overrides["admin/users/list"] = (HttpStatusCode.OK, body);

        // Act
        var result = await fixture.Mint();

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(2);
        fixture.Server.Writes.ShouldBe(["user/login"]);
    }

    [Fact]
    public async Task A_user_list_with_an_empty_entry_passes_the_existence_check_and_the_run_reaches_the_probe()
    {
        // Arrange
        using var fixture = new MetricsTokenFixture();
        fixture.Server.Overrides["admin/users/list"] = (HttpStatusCode.OK, """{"status":"ok","response":{"users":[null,{"username":"admin"}]}}""");

        // Act
        var result = await fixture.Mint();

        // Assert
        result.ShouldNotLeakSecrets();
        // WHY: the same override answers the token's privileged probe, so the run proceeds past the existence check and then fails there.
        result.ShouldFail(1, "Settings or Administration");
    }

    [Theory]
    [InlineData("dashboard/metrics/text", 1)]
    [InlineData("settings/get", 2)]
    public async Task A_transport_fault_while_probing_discards_the_token(string path, int exit)
    {
        // Arrange
        using var fixture = new MetricsTokenFixture();
        fixture.Server.Faults.Add(path);

        // Act
        var result = await fixture.Mint();

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(exit);
        fixture.Server.ShouldHaveNoMintedAccount();
    }

    [Fact]
    public async Task A_server_error_on_a_privileged_probe_is_not_a_refusal()
    {
        // Arrange
        using var fixture = new MetricsTokenFixture();
        fixture.Server.Overrides["settings/get"] = (HttpStatusCode.InternalServerError, "");

        // Act
        var result = await fixture.Mint();

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(2);
        fixture.Server.Tokens.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_generated_password_is_random_per_mint_and_never_printed()
    {
        // Arrange
        using var first = new MetricsTokenFixture(generatePassword: true);
        using var second = new MetricsTokenFixture(generatePassword: true);

        var one = await first.Mint();
        one.ShouldNotLeakSecrets();

        // Act
        var two = await second.Mint();

        // Assert
        two.ShouldNotLeakSecrets();
        one.ShouldSucceed();
        two.ShouldSucceed();
        var firstPassword = first.Server.Requests.Where(request => request.Path == "admin/users/create").ShouldHaveSingleItem().Form["pass"];
        var secondPassword = second.Server.Requests.Where(request => request.Path == "admin/users/create").ShouldHaveSingleItem().Form["pass"];
        firstPassword.ShouldNotBe(secondPassword);
        firstPassword.Length.ShouldBeGreaterThan(40);
    }

    [Fact]
    public async Task Verify_accepts_a_token_that_reads_metrics_and_is_refused_administration()
    {
        // Arrange
        using var fixture = new MetricsTokenFixture();
        var token = fixture.Server.Issue("metrics");

        // Act
        var result = await fixture.Verify(token);

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldSucceed();
        result.Output.ShouldContain("OK", StringComparison.Ordinal);
        fixture.Server.Requests.All(request => request.Bearer == token).ShouldBeTrue();
        fixture.Server.Writes.ShouldBeEmpty();
        fixture.Reads.ShouldBe(["METRICS_TOKEN_TEST"]);
    }

    [Theory]
    [InlineData("cannot_read_metrics", "cannot read the metrics endpoint")]
    [InlineData("reaches_administration", "Settings or Administration")]
    public async Task Verify_fails_a_token_that_cannot_read_or_can_administer(string flaw, string reason)
    {
        // Arrange
        using var fixture = new MetricsTokenFixture();
        fixture.Server.MayReadMetrics = flaw != "cannot_read_metrics";
        fixture.Server.MayReadAdministration = flaw == "reaches_administration";

        // Act
        var result = await fixture.Verify(fixture.Server.Issue("metrics"));

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldFail(1, reason);
    }

    [Fact]
    public async Task Verify_fails_closed_when_the_answer_is_not_recognised()
    {
        // Arrange
        using var fixture = new MetricsTokenFixture();
        fixture.Server.PrivilegedBody = """{"status":"error","errorMessage":"Something unexpected happened."}""";

        // Act
        var result = await fixture.Verify(fixture.Server.Issue("metrics"));

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldFail(2, "were not measured");
    }

    [Fact]
    public async Task Verify_rejects_a_token_the_server_does_not_know()
    {
        // Arrange
        using var fixture = new MetricsTokenFixture();
        fixture.Server.MetricsBody = """{"status":"invalid-token"}""";

        // Act
        var result = await fixture.Verify("unknown-token-value");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(1);
    }

    [Theory]
    [InlineData("BAD=NAME")]
    [InlineData("")]
    public async Task Verify_without_a_usable_token_reference_reports_it_missing(string reference)
    {
        // Arrange
        using var fixture = new MetricsTokenFixture();

        // Act
        var result = await fixture.Verify("token", reference: reference);

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldFail(2, "MISSING");
        fixture.Server.Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task Verify_with_an_empty_token_variable_reports_it_missing()
    {
        // Arrange
        using var fixture = new MetricsTokenFixture();

        // Act
        var result = await fixture.VerifyDefault();

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldFail(2, "MISSING");
        fixture.Reads.ShouldBe(["TECHNITIUM_METRICS_TOKEN"]);
    }

    [Theory]
    [InlineData("user: metrics", "user: admin")]
    [InlineData("user: metrics", "user: Metrics")]
    [InlineData("user: metrics", "user: 'bad user'")]
    [InlineData("user: metrics", "user: ''")]
    [InlineData("tokenName: scrape", "tokenName: ' scrape'")]
    [InlineData("tokenName: scrape", "tokenName: scrape\n  extra: field")]
    [InlineData("version: 1", "version: 2")]
    [InlineData("username: admin", "username: Metrics")]
    [InlineData("passwordRef: TECHNITIUM_TEST_PASSWORD", "passwordRef: A=B")]
    public async Task Invalid_declarations_never_read_a_credential_or_contact_the_server(string source, string invalid)
    {
        // Arrange
        using var fixture = new MetricsTokenFixture();
        var data = MetricsTokenFixture.Declaration.Replace(source, invalid, StringComparison.Ordinal);

        var minted = await fixture.Mint(data);
        minted.ShouldNotLeakSecrets();

        // Act
        var verified = await fixture.Verify("token", data);

        // Assert
        verified.ShouldNotLeakSecrets();
        minted.ShouldFail(2, "Invalid Technitium metrics token declaration");
        verified.ExitCode.ShouldBe(2);
        fixture.Reads.ShouldBeEmpty();
        fixture.Server.Requests.ShouldBeEmpty();
    }
}
