namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Proves that the Radicale smoke check passes a healthy ingress with only the declared requests and fails each fault by name.</summary>
public sealed class RadicaleSmokeTests
{
    [Fact]
    public async Task A_healthy_site_passes_and_sends_only_get_and_propfind_for_each_declared_path_in_account_order()
    {
        // Arrange
        using var f = new RadicaleSmokeFixture();

        // Act
        var result = await f.Run();

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(0, result.Output);
        result.Output.ReplaceLineEndings("\n").ShouldBe("""
            OK https://cal.example.test/shared/ -> 401 anonymously
            OK /.well-known/caldav -> 302 https://cal.example.test/ (Radicale's own answer)
            OK PROPFIND /alice/ -> 207 as alice
            OK PROPFIND /alice/appointments/ -> 207 as alice
            OK PROPFIND /alice/family/ -> 207 as alice
            OK PROPFIND /shared/family/ -> 207 as alice
            OK GET /alice/family/restore-canary.ics -> 200 as alice (the link resolves to /shared/family)
            OK PROPFIND /bob/ -> 207 as bob
            OK PROPFIND /bob/appointments/ -> 207 as bob
            OK PROPFIND /bob/family/ -> 207 as bob
            OK PROPFIND /shared/family/ -> 207 as bob
            OK GET /bob/family/restore-canary.ics -> 200 as bob (the link resolves to /shared/family)

            """);
        f.Server.Requests.Select(static r => r.Method).Distinct().Order(StringComparer.Ordinal).ToArray().ShouldBe(["GET", "PROPFIND"]);
        f.Server.Requests.Count(static r => r.Credentialed).ShouldBe(10);
    }

    [Fact]
    public async Task A_site_that_answers_anonymously_is_reported_as_having_auth_off()
    {
        // Arrange
        using var f = new RadicaleSmokeFixture();
        f.Server.AuthOff = true;

        // Act
        var result = await f.Run();

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(1);
        result.Output.ShouldContain("FAIL https://cal.example.test/shared/ answered 200 anonymously - auth is off", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(503, "unexpected 503")]
    [InlineData(302, "unexpected 302")]
    public async Task An_unexpected_anonymous_status_is_named(int status, string expected)
    {
        // Arrange
        using var f = new RadicaleSmokeFixture();
        f.Server.AnonymousStatus = (System.Net.HttpStatusCode)status;

        // Act
        var result = await f.Run();

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(1);
        result.Output.ShouldContain(expected, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_site_that_is_down_fails_every_check_and_nothing_reads_as_healthy()
    {
        // Arrange
        using var f = new RadicaleSmokeFixture();
        f.Server.Down = true;

        // Act
        var result = await f.Run();

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(2);
        result.Output.ShouldNotContain("OK ", StringComparison.Ordinal);
        result.Output.ShouldContain("UNPROVEN https://cal.example.test/shared/: no answer within the deadline", StringComparison.Ordinal);
        result.Output.ShouldContain("UNPROVEN /.well-known/caldav: no answer", StringComparison.Ordinal);
        result.Output.ShouldContain("UNPROVEN PROPFIND /alice/: no answer", StringComparison.Ordinal);
        f.Server.Requests.Count(static r => r.Credentialed).ShouldBe(2);
    }

    [Fact]
    public async Task A_discovery_address_that_does_not_redirect_to_a_root_is_refused()
    {
        // Arrange
        using var f = new RadicaleSmokeFixture();
        f.Server.WellKnown = null;

        // Act
        var result = await f.Run();

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(1);
        result.Output.ShouldContain("FAIL /.well-known/caldav: HTTP 200", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_wrong_password_fails_every_path_of_that_account_with_one_attempt_each_and_no_retry()
    {
        // Arrange
        using var f = new RadicaleSmokeFixture();
        f.Secrets["BOB_REF"] = "not-the-password";

        // Act
        var result = await f.Run();

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(1);
        result.Output.ShouldContain("FAIL PROPFIND /bob/ as bob: 401 (207 expected)", StringComparison.Ordinal);
        result.Output.ShouldNotContain("not-the-password", StringComparison.Ordinal);
        f.Server.Requests.Count(static r => r.Path == "/bob/").ShouldBe(1);
        f.Server.Requests.Count(static r => r.Path.StartsWith("/alice/", StringComparison.Ordinal)).ShouldBe(4);
    }

    [Fact]
    public async Task A_collection_that_did_not_render_is_named_and_the_other_paths_are_still_probed()
    {
        // Arrange
        using var f = new RadicaleSmokeFixture();
        f.Server.Missing = "/alice/appointments/";

        // Act
        var result = await f.Run();

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(1);
        result.Output.ShouldContain("FAIL PROPFIND /alice/appointments/ as alice: 404 (207 expected)", StringComparison.Ordinal);
        result.Output.ShouldContain("OK PROPFIND /alice/family/ -> 207 as alice", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_link_that_answers_propfind_but_does_not_serve_the_canary_is_refused()
    {
        // Arrange
        using var f = new RadicaleSmokeFixture();
        f.Server.LinkResolves = false;

        // Act
        var result = await f.Run();

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(1);
        result.Output.ShouldContain("FAIL GET /alice/family/restore-canary.ics as alice: HTTP 404 (200 expected) - /alice/family/ does not resolve to /shared/family", StringComparison.Ordinal);
        result.Output.ShouldContain("OK PROPFIND /alice/family/ -> 207 as alice", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_connection_that_breaks_during_an_account_skips_the_rest_of_that_account_only()
    {
        // Arrange
        using var f = new RadicaleSmokeFixture();
        f.Server.Broken = "/alice/appointments/";

        // Act
        var result = await f.Run();

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(2);
        result.Output.ShouldContain("UNPROVEN PROPFIND /alice/appointments/: no answer", StringComparison.Ordinal);
        result.Output.ShouldNotContain("GET /alice/", StringComparison.Ordinal);
        result.Output.ShouldContain("OK GET /bob/family/restore-canary.ics", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("CHANGE_ME")]
    [InlineData("todo")]
    public async Task A_credential_that_is_missing_or_a_placeholder_is_unproven_and_nothing_is_sent_for_it(string value)
    {
        // Arrange
        using var f = new RadicaleSmokeFixture();
        f.Secrets["ALICE_REF"] = value;

        // Act
        var result = await f.Run();

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(2);
        result.Output.ShouldContain("UNPROVEN the alice login was never tested: the variable ALICE_REF is not set or is a placeholder", StringComparison.Ordinal);
        f.Server.Requests.Count(static r => r.Path.StartsWith("/alice/", StringComparison.Ordinal)).ShouldBe(0);
    }

    [Theory]
    [InlineData("version: 1", "version: 2")]
    [InlineData("origin: https://cal.example.test", "origin: http://cal.example.test")]
    [InlineData("origin: https://cal.example.test", "origin: https://cal.example.test/prefix")]
    [InlineData("shared: shared/family", "shared: ../family")]
    [InlineData("shared: shared/family", "shared: a/b/c/d/e")]
    [InlineData("shared: shared/family", "shared: ''")]
    [InlineData("shared: shared/family", "shared: ./family")]
    [InlineData("shared: shared/family", "shared: shared//family")]
    [InlineData("shared: shared/family", "shared: shared/has space")]
    [InlineData("shared: shared/family", "shared: ..")]
    [InlineData("link: family", "link: 'a b'")]
    [InlineData("canary: restore-canary.ics", "canary: ../x")]
    [InlineData("  - appointments\n", "  - appointments\n  - appointments\n")]
    [InlineData("  - appointments\n", "  - 'a/b'\n")]
    [InlineData("passwordRef: BOB_REF", "passwordRef: ALICE_REF")]
    [InlineData("passwordRef: BOB_REF", "passwordRef: PASSWORD=x")]
    [InlineData("user: bob", "user: alice")]
    [InlineData("user: bob", "user: 'b o b'")]
    [InlineData("accounts:", "unknown: 1\naccounts:")]
    [InlineData("collections:\n  - appointments\n", "collections: !tagged\n")]
    public async Task Invalid_declarations_never_read_a_credential_or_start_the_transport(string source, string invalid)
    {
        // Arrange
        using var f = new RadicaleSmokeFixture();

        // Act
        var data = RadicaleSmokeFixture.Declaration.Replace(source, invalid, StringComparison.Ordinal);

        // Assert
        data.ShouldNotBe(RadicaleSmokeFixture.Declaration);

        var result = await f.Run(data);
        result.ShouldNotLeakSecrets();

        result.ExitCode.ShouldBe(2);
        result.Output.ShouldStartWith("Invalid Radicale smoke declaration", StringComparison.Ordinal);
        f.SecretReads.ShouldBe(0);
        f.Transports.ShouldBe(0);
    }

    [Fact]
    public async Task A_declaration_without_accounts_or_collections_is_judged_on_what_it_declares()
    {
        // Arrange
        using var f = new RadicaleSmokeFixture();

        // Act
        var none = RadicaleSmokeFixture.Declaration.Replace("accounts:", "accounts: []\nignored:", StringComparison.Ordinal);
        var smokeRun = await f.Run(none);

        // Assert
        smokeRun.ShouldNotLeakSecrets();
        smokeRun.ExitCode.ShouldBe(2);

        var bare = RadicaleSmokeFixture.Declaration.Replace("collections:\n  - appointments\n", string.Empty, StringComparison.Ordinal);
        var result = await f.Run(bare);
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(0, result.Output);
        result.Output.ShouldNotContain("appointments", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("0")]
    [InlineData("-1")]
    [InlineData("NaN")]
    [InlineData("99999999999")]
    public async Task A_timeout_outside_the_supported_range_is_refused_before_anything_runs(string timeout)
    {
        // Arrange
        using var f = new RadicaleSmokeFixture();

        // Act
        var result = await f.Run(timeout: timeout);

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(2);
        result.Output.ShouldContain("finite per-request timeout", StringComparison.Ordinal);
        f.Transports.ShouldBe(0);
    }

    [Fact]
    public async Task A_missing_declaration_names_no_path()
    {
        // Act
        var result = await InventoryCommandHarness.Invoke(["radicale", "smoke", "--site", Path.Join(Path.GetTempPath(), "no-such-radicale-declaration.yml")]);

        // Assert
        result.ExitCode.ShouldBe(2);
        result.Error.ShouldBe("Invalid Radicale smoke declaration.\n");
    }
}
