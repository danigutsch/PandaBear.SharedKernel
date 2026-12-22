using System.Net;
using System.Text.Json.Nodes;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Proves that the audit is read-only, walks every page, accounts for each object once, and never prints a raw object.</summary>
public sealed class AuthentikAuditTests
{
    private static readonly string[] Projection = ["kind", "identity", "managed", "verdict"];

    [Fact]
    public async Task Verify_passes_when_every_present_object_is_declared_managed_or_recorded_live_only()
    {
        // Arrange
        using var f = new AuthentikFixture();

        // Act
        var result = await f.Run("audit", "verify");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(0, result.Output);
        result.Output.ShouldContain("MANAGED property mapping Default email scope: authentik.io/providers/oauth2/scope-email", StringComparison.Ordinal);
        result.Output.ShouldContain("LIVE-ONLY brand console.test: made in the console before blueprints existed", StringComparison.Ordinal);
        result.Output.ShouldContain("OK 4 declared, 1 managed by authentik, 1 recorded live-only, 0 unaccounted", StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_undeclared_object_fails_verify_by_name_and_declaring_it_makes_verify_pass()
    {
        // Arrange
        using var f = new AuthentikFixture();
        f.Server.Add("group", new JsonObject { ["pk"] = "g9", ["name"] = "hand-made" });

        // Act
        var failed = await f.Run("audit", "verify");

        // Assert
        failed.ShouldNotLeakSecrets();
        failed.ExitCode.ShouldBe(1);
        failed.Output.ShouldContain("UNACCOUNTED group hand-made", StringComparison.Ordinal);
        failed.Output.ShouldContain("FAIL 4 declared, 1 managed by authentik, 1 recorded live-only, 1 unaccounted", StringComparison.Ordinal);
        var declared = AuthentikFixture.Declaration.Replace("- ops-team", "- ops-team\n      - hand-made", StringComparison.Ordinal);
        var verifyRun = await f.Run("audit", "verify", declared);
        verifyRun.ShouldNotLeakSecrets();
        verifyRun.ExitCode.ShouldBe(0);
    }

    [Fact]
    public async Task Every_request_is_a_get_that_carries_the_token_and_asks_for_a_page()
    {
        // Arrange
        using var f = new AuthentikFixture();

        // Act, Assert
        var verifyRun = await f.Run("audit", "verify");
        verifyRun.ShouldNotLeakSecrets();
        verifyRun.ExitCode.ShouldBe(0);
        f.Server.Requests.Count.ShouldBe(AuthentikKind.All.Count + 1);
        f.Server.Requests.Where(static request => !request.Path.EndsWith("/core/users/me/", StringComparison.Ordinal)).All(static request => request.Method == "GET" && request.Authorization == "Bearer " + FakeAuthentik.Token && request.Path.Contains("page=1&page_size=200", StringComparison.Ordinal)).ShouldBeTrue();
        f.Server.Requests.ShouldContain(static request => request.Path == "/api/v3/core/groups/?include_users=false&page=1&page_size=200");
    }

    [Fact]
    public async Task Every_page_is_read_so_an_undeclared_object_on_a_late_page_is_found()
    {
        // Arrange
        using var f = new AuthentikFixture();
        f.Server.PageSize = 1;
        f.Server.Add("group", new JsonObject { ["pk"] = "g8", ["name"] = "also-declared" });
        f.Server.Add("group", new JsonObject { ["pk"] = "g9", ["name"] = "late-and-undeclared" });

        // Act
        var result = await f.Run("audit", "verify", AuthentikFixture.Declaration.Replace("- ops-team", "- ops-team\n      - also-declared", StringComparison.Ordinal));

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(1);
        result.Output.ShouldContain("UNACCOUNTED group late-and-undeclared", StringComparison.Ordinal);
        f.Server.Requests.ShouldContain(static request => request.Path.Contains("page=3", StringComparison.Ordinal));
    }

    [Fact]
    public async Task An_object_without_an_identity_is_reported_by_key_and_a_declared_second_field_still_matches()
    {
        // Arrange
        using var f = new AuthentikFixture();
        f.Server.Add("stage", new JsonObject { ["pk"] = 5 });
        f.Server.Add("policy", new JsonObject { ["pk"] = "p1", ["name"] = "empty-managed", ["managed"] = string.Empty });

        // Act
        var result = await f.Run("audit", "verify");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(1);
        result.Output.ShouldContain("UNACCOUNTED stage <no name: pk 5>", StringComparison.Ordinal);
        result.Output.ShouldContain("UNACCOUNTED policy empty-managed", StringComparison.Ordinal);
        result.Output.ShouldNotContain("Embedded Outpost", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_declaration_wins_over_the_ledger_and_the_ledger_wins_over_authentik_ownership()
    {
        // Arrange
        using var f = new AuthentikFixture();
        const string declaration = """
            version: 1
            server: https://auth.test
            operator:
              account: operator-example
              tokenRef: AK_TOKEN_REF
            audit:
              declared:
                outpost:
                  - authentik.io/outposts/embedded
              liveOnly:
                - kind: outpost
                  identity: Embedded Outpost
                  reason: recorded although declared
                - kind: propertyMapping
                  identity: Default email scope
                  reason: recorded and also owned by authentik
            """;

        // Act
        var result = await f.Run("audit", "verify", declaration);

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(1);
        result.Output.ShouldContain("LIVE-ONLY property mapping Default email scope: recorded and also owned by authentik", StringComparison.Ordinal);
        result.Output.ShouldNotContain("MANAGED", StringComparison.Ordinal);
        result.Output.ShouldNotContain("outpost", StringComparison.Ordinal);
        result.Output.ShouldContain("FAIL 1 declared, 0 managed by authentik, 1 recorded live-only, 4 unaccounted", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Export_prints_only_the_projection_and_never_a_raw_object()
    {
        // Arrange
        using var f = new AuthentikFixture();

        // Act
        var result = await f.Run("audit", "export");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(0, result.Output);
        var rows = JsonNode.Parse(result.Output)!.AsArray();
        rows.Count.ShouldBe(6);
        rows.All(static row => row!.AsObject().Select(static pair => pair.Key).SequenceEqual(Projection)).ShouldBeTrue();
        rows.Select(static row => row!["verdict"]!.GetValue<string>()).Order().ToArray().ShouldBe(["declared", "declared", "declared", "declared", "live-only", "managed"]);
        rows.Where(static row => row!["kind"]!.GetValue<string>() == "property mapping").ShouldHaveSingleItem()!["managed"]!.GetValue<string>().ShouldBe("authentik.io/providers/oauth2/scope-email");
    }

    [Fact]
    public async Task Export_to_a_file_is_atomic_replaces_a_previous_file_and_is_readable_only_by_its_owner()
    {
        // Arrange
        using var f = new AuthentikFixture();
        var path = f.PathOf("export.json");
        await File.WriteAllTextAsync(path, "stale", TestContext.Current.CancellationToken);

        // Act
        var result = await f.Run("audit", "export", extra: ["--output", path]);

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(0, result.Output);
        result.Output.ShouldContain("OK exported 6 objects", StringComparison.Ordinal);
        var written = await File.ReadAllTextAsync(path, TestContext.Current.CancellationToken);
        JsonNode.Parse(written)!.AsArray().Count.ShouldBe(6);
        written.ShouldContain("wiki-provider", StringComparison.Ordinal);
        written.ShouldNotContain(FakeAuthentik.ClientSecret, StringComparison.Ordinal);
        written.ShouldNotContain(FakeAuthentik.Token, StringComparison.Ordinal);
        Directory.GetFiles(f.PathOf(".")).Select(Path.GetFileName).Order().ToArray().ShouldBe(["export.json", "private-authentik.yml"]);
        if (!OperatingSystem.IsWindows())
        {
            File.GetUnixFileMode(path).ShouldBe(UnixFileMode.UserRead | UnixFileMode.UserWrite);
        }
    }

    [Fact]
    public async Task An_export_that_cannot_be_written_fails_without_a_partial_file()
    {
        // Arrange
        using var f = new AuthentikFixture();
        var path = f.PathOf("missing-directory/export.json");

        // Act
        var result = await f.Run("audit", "export", extra: ["--output", path]);

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(2);
        result.Output.ShouldContain("The export file could not be written.", StringComparison.Ordinal);
        File.Exists(path).ShouldBeFalse();
    }

    [Theory]
    [InlineData(HttpStatusCode.Forbidden)]
    [InlineData(HttpStatusCode.Found)]
    [InlineData(HttpStatusCode.InternalServerError)]
    public async Task A_refusal_or_redirect_fails_the_run_and_names_the_status_without_a_report(HttpStatusCode status)
    {
        // Arrange
        using var f = new AuthentikFixture();
        f.Server.OverrideStatus = status;

        // Act
        var result = await f.Run("audit", "verify");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(2);
        result.Output.ShouldContain($"(HTTP {(int)status})", StringComparison.Ordinal);
        result.Output.ShouldNotContain("OK ", StringComparison.Ordinal);
        f.Server.Requests.Count.ShouldBe(2);
    }

    [Theory]
    [InlineData("""{"results":[],"pagination":{"next":"soon"}}""")]
    [InlineData("""{"pagination":{"next":0}}""")]
    [InlineData("""{"results":["text"]}""")]
    [InlineData("""{"results":{}}""")]
    [InlineData("[]")]
    [InlineData("not json")]
    public async Task A_listing_in_the_wrong_shape_is_never_read_as_an_empty_one(string body)
    {
        // Arrange
        using var f = new AuthentikFixture();
        f.Server.Override = body;

        // Act
        var result = await f.Run("audit", "verify");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(2);
        result.Output.ShouldContain("Authentik did not confirm the declared state", StringComparison.Ordinal);
        result.Output.ShouldNotContain("OK ", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_listing_that_never_ends_is_refused_instead_of_followed_forever()
    {
        // Arrange
        using var f = new AuthentikFixture();
        f.Server.Endless = true;

        // Act, Assert
        var verifyRun = await f.Run("audit", "verify");
        verifyRun.ShouldNotLeakSecrets();
        verifyRun.ExitCode.ShouldBe(2);
        f.Server.Requests.Count.ShouldBe(501);
    }

    [Theory]
    [InlineData("""{"results":[]}""", 0)]
    [InlineData("""{"results":[],"pagination":{"next":null}}""", 0)]
    [InlineData("""{"results":[],"pagination":5}""", 2)]
    [InlineData("""{"results":[],"pagination":{"next":[]}}""", 2)]
    public async Task A_listing_without_a_next_page_ends_and_a_malformed_pagination_fails(string body, int expected)
    {
        // Arrange
        using var f = new AuthentikFixture();
        f.Server.Override = body;

        // Act
        var result = await f.Run("audit", "verify");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(expected, result.Output);
    }

    [Fact]
    public async Task Members_that_are_not_text_do_not_identify_an_object()
    {
        // Arrange
        using var f = new AuthentikFixture();
        f.Server.Add("stage", new JsonObject { ["pk"] = 7, ["name"] = 5, ["managed"] = true });
        f.Server.Add("stage", new JsonObject { ["pk"] = 8, ["name"] = "  " });

        // Act
        var result = await f.Run("audit", "verify");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(1);
        result.Output.ShouldContain("UNACCOUNTED stage <no name: pk 7>", StringComparison.Ordinal);
        result.Output.ShouldContain("UNACCOUNTED stage <no name: pk 8>", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Export_marks_an_unaccounted_object_and_still_exits_zero()
    {
        // Arrange
        using var f = new AuthentikFixture();
        f.Server.Add("flow", new JsonObject { ["pk"] = "f1", ["slug"] = "hand-made-flow" });

        // Act
        var result = await f.Run("audit", "export");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(0, result.Output);
        JsonNode.Parse(result.Output)!.AsArray().Where(static row => row!["verdict"]!.GetValue<string>() == "unaccounted").ShouldHaveSingleItem()!["identity"]!.GetValue<string>().ShouldBe("hand-made-flow");
    }

    [Fact]
    public async Task A_declaration_without_a_ledger_is_valid()
    {
        // Arrange
        using var f = new AuthentikFixture();
        var declaration = AuthentikFixture.Declaration[..AuthentikFixture.Declaration.IndexOf("  liveOnly:", StringComparison.Ordinal)];

        // Act
        var result = await f.Run("audit", "verify", declaration);

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(1);
        result.Output.ShouldContain("UNACCOUNTED brand console.test", StringComparison.Ordinal);
    }

    [Theory]
    [MemberData(nameof(Faults))]
    public async Task A_dropped_connection_or_timeout_fails_the_run_without_assuming_state(Exception fault)
    {
        // Arrange
        using var f = new AuthentikFixture();
        f.Server.Fault = fault;

        // Act
        var result = await f.Run("audit", "verify");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(2);
        result.Output.ShouldContain("Authentik did not confirm the declared state.", StringComparison.Ordinal);
    }

    /// <summary>Gets the failures that a transport can raise.</summary>
    public static TheoryData<Exception> Faults => new() { new IOException("reset"), new TaskCanceledException("timeout"), new HttpRequestException("refused") };

    [Fact]
    public async Task Without_injected_seams_the_environment_supplies_the_token_and_a_closed_port_is_unconfirmed()
    {
        // Arrange
        using var scope = await AuthentikDefaultsScope.Create(TestContext.Current.CancellationToken);

        // Act
        var missing = await AuthentikFixture.RunDefault(scope.Path);

        // Assert
        missing.Output.ShouldContain("missing or malformed", StringComparison.Ordinal);
        scope.SetToken("environment-token");
        var refused = await AuthentikFixture.RunDefault(scope.Path);
        refused.ExitCode.ShouldBe(2);
        refused.Output.ShouldContain("Authentik did not confirm the declared state.", StringComparison.Ordinal);
        refused.Output.ShouldNotContain("environment-token", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("two words")]
    [InlineData("bad\ntoken")]
    [InlineData("LONG")]
    public async Task A_token_that_cannot_be_a_bearer_value_is_refused_before_any_request(string token)
    {
        // Arrange
        token = token == "LONG" ? new string('a', 4097) : token;
        using var f = new AuthentikFixture();

        // Act, Assert
        var verifyRun = await f.Run("audit", "verify", token: token);
        verifyRun.ShouldNotLeakSecrets();
        verifyRun.Output.ShouldContain("missing or malformed", StringComparison.Ordinal);
        f.Transports.ShouldBe(0);
    }

    [Fact]
    public async Task A_declaration_that_cannot_be_read_as_text_or_as_a_file_is_refused_before_the_token()
    {
        // Arrange
        using var f = new AuthentikFixture();

        // Act
        await File.WriteAllBytesAsync(f.PathOf("private-authentik.yml"), [0xFF, 0xFE, 0xFD], TestContext.Current.CancellationToken);
        var verifyRun = await f.Run("audit", "verify", declared: false);

        // Assert
        verifyRun.ShouldNotLeakSecrets();
        verifyRun.Output.ShouldContain("Invalid Authentik site declaration: The declaration is not valid UTF-8.", StringComparison.Ordinal);
        File.Delete(f.PathOf("private-authentik.yml"));
        Directory.CreateDirectory(f.PathOf("private-authentik.yml"));
        var secondVerifyRun = await f.Run("audit", "verify", declared: false);
        secondVerifyRun.ShouldNotLeakSecrets();
        secondVerifyRun.Output.ShouldContain("Invalid Authentik site declaration.", StringComparison.Ordinal);
        f.SecretReads.ShouldBe(0);
    }

    [Fact]
    public async Task A_cancellation_requested_by_the_caller_is_not_reported_as_an_unconfirmed_state()
    {
        // Arrange
        using var f = new AuthentikFixture();

        // Act
        var result = await f.RunCanceled();

        // Assert
        result.ExitCode.ShouldNotBe(0);
        result.Output.ShouldNotContain("did not confirm", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_loopback_HTTP_origin_is_accepted()
    {
        // Arrange
        using var f = new AuthentikFixture();

        // Act, Assert
        var verifyRun = await f.Run("audit", "verify", AuthentikFixture.Declaration.Replace("https://auth.test", "http://127.0.0.1:9000", StringComparison.Ordinal));
        verifyRun.ShouldNotLeakSecrets();
        verifyRun.ExitCode.ShouldBe(0);
    }

    [Fact]
    public async Task A_next_page_that_does_not_advance_ends_the_listing()
    {
        // Arrange
        using var f = new AuthentikFixture();
        f.Server.NextOverride = JsonValue.Create(1);

        // Act, Assert
        var verifyRun = await f.Run("audit", "verify");
        verifyRun.ShouldNotLeakSecrets();
        verifyRun.ExitCode.ShouldBe(0);
    }

    [Fact]
    public async Task A_wrong_token_changes_nothing_and_the_retry_with_the_right_token_succeeds()
    {
        // Arrange
        using var f = new AuthentikFixture();

        // Act
        var refused = await f.Run("audit", "verify", token: "wrong-token");

        // Assert
        refused.ShouldNotLeakSecrets();
        refused.ExitCode.ShouldBe(2);
        refused.Output.ShouldContain("(HTTP 403)", StringComparison.Ordinal);
        f.Server.Requests.Count.ShouldBe(1);
        var verifyRun = await f.Run("audit", "verify");
        verifyRun.ShouldNotLeakSecrets();
        verifyRun.ExitCode.ShouldBe(0);
    }

    [Fact]
    public async Task A_missing_token_or_section_or_declaration_sends_nothing()
    {
        // Arrange
        using var f = new AuthentikFixture();

        // Act, Assert
        var verifyRun = await f.Run("audit", "verify", token: " ");
        verifyRun.ShouldNotLeakSecrets();
        verifyRun.Output.ShouldContain("token named by the declaration is missing", StringComparison.Ordinal);
        var blueprintsOnly = AuthentikFixture.Declaration[..AuthentikFixture.Declaration.IndexOf("audit:", StringComparison.Ordinal)] + AuthentikFixture.Declaration[AuthentikFixture.Declaration.IndexOf("blueprints:", StringComparison.Ordinal)..];
        var secondVerifyRun = await f.Run("audit", "verify", blueprintsOnly);
        secondVerifyRun.ShouldNotLeakSecrets();
        secondVerifyRun.Output.ShouldContain("has no audit section", StringComparison.Ordinal);
        using var empty = new AuthentikFixture();
        var thirdVerifyRun = await empty.Run("audit", "verify", declared: false);
        thirdVerifyRun.ShouldNotLeakSecrets();
        thirdVerifyRun.Output.ShouldContain("Invalid Authentik site declaration.", StringComparison.Ordinal);
        f.Transports.ShouldBe(0);
        f.Server.Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task The_failing_count_line_goes_to_standard_error_and_the_listing_stays_on_standard_output()
    {
        // Arrange
        using var f = new AuthentikFixture();
        f.Server.Add("group", new JsonObject { ["pk"] = "g9", ["name"] = "hand-made" });

        // Act
        var result = await f.RunStreams("audit", "verify");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(1);
        result.Error.ShouldBe("FAIL 4 declared, 1 managed by authentik, 1 recorded live-only, 1 unaccounted\n");
        result.Output.ShouldContain("UNACCOUNTED group hand-made", StringComparison.Ordinal);
        result.Output.ShouldNotContain("FAIL", StringComparison.Ordinal);
    }
}
