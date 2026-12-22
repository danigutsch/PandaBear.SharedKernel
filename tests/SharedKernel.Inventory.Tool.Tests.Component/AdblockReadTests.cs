using System.Net;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Proves that <c>plan</c> and <c>verify</c> only read, and that verification fails on drift and on blocking that does not block.</summary>
public sealed class AdblockReadTests
{
    [Fact]
    public async Task Plan_reports_every_pending_change_by_name_and_sends_no_write()
    {
        // Arrange
        using var fixture = new AdblockFixture();

        // Act
        var result = await fixture.Run("plan");

        // Assert
        result.ShouldNotLeakSecrets();
        result.Exit.ShouldBe(0, result.Error);
        var report = result.Report!;
        report["ok"]!.GetValue<bool>().ShouldBeFalse();
        report.Actions("planned_actions").ShouldBe(["set_blocking_settings", "add_allowed_domain:media.example.test", "add_allowed_domain:shop.example.test",
            "add_blocked_domain:tracker.example.test", "force_update_block_lists"]);
        report["planned_actions"]![0]!["fields"]!.AsArray().Select(item => (string)item!).ShouldBe(["enableBlocking", "blockListUrls", "blockingBypassList"]);
        report["planned_actions"]![0]!["add_blocklist_urls"]!.AsArray().Select(item => (string)item!).ShouldBe(["https://lists.example.test/ads.txt?<query omitted>"]);
        fixture.ShouldHaveOnlySignedInAndOut();
    }

    [Fact]
    public async Task Plan_of_a_converged_server_is_empty()
    {
        // Arrange
        using var fixture = AdblockFixture.Converged();

        // Act
        var result = await fixture.Run("plan");

        // Assert
        result.ShouldNotLeakSecrets();
        result.Exit.ShouldBe(0);
        result.Report!["ok"]!.GetValue<bool>().ShouldBeTrue();
        result.Report["changes"]!.GetValue<int>().ShouldBe(0);
        result.Report!.Actions("planned_actions").ShouldBeEmpty();
        result.Report!.Drift().ShouldBeEmpty();
    }

    [Theory]
    [InlineData("missing_allow_fqdns", "add_allowed_domain:media.example.test")]
    [InlineData("missing_block_fqdns", "add_blocked_domain:tracker.example.test")]
    [InlineData("missing_blocklist_urls", "set_blocking_settings,force_update_block_lists")]
    [InlineData("unexpected_blocking_bypass_entries", "set_blocking_settings,force_update_block_lists")]
    [InlineData("blocking_type_mismatch", "set_blocking_settings,force_update_block_lists")]
    public async Task Changing_one_declared_item_plans_only_that_item(string kind, string expected)
    {
        // Arrange
        using var fixture = AdblockFixture.Converged();
        fixture.Break(kind);

        // Act
        var result = await fixture.Run("plan");

        // Assert
        result.ShouldNotLeakSecrets();
        result.Exit.ShouldBe(0);
        string.Join(',', result.Report!.Actions("planned_actions")).ShouldBe(expected);
        fixture.Server.Writes.ShouldBe(["user/login"]);
    }

    [Fact]
    public async Task Verify_of_a_converged_server_succeeds_and_proves_resolution()
    {
        // Arrange
        using var fixture = AdblockFixture.Converged();

        // Act
        var result = await fixture.Run("verify");

        // Assert
        result.ShouldNotLeakSecrets();
        result.Exit.ShouldBe(0, result.Error);
        var proof = result.Report!["resolution_proof"]!;
        proof["ok"]!.GetValue<bool>().ShouldBeTrue();
        proof["allow_resolution"]!.AsArray().Count.ShouldBe(2);
        proof["blocked_probe"]!["enforced"]!.GetValue<bool>().ShouldBeTrue();
        proof["blocked_probe"]!["looks_blocked"]!.GetValue<bool>().ShouldBeTrue();
        fixture.Server.Writes.ShouldBe(["user/login"]);
    }

    [Theory]
    [InlineData("blocking_disabled_live")]
    [InlineData("missing_blocklist_urls")]
    [InlineData("unexpected_blocklist_urls")]
    [InlineData("unexpected_blocking_bypass_entries")]
    [InlineData("missing_blocking_bypass_entries")]
    [InlineData("blocking_type_mismatch")]
    [InlineData("missing_allow_fqdns")]
    [InlineData("missing_block_fqdns")]
    public async Task Verify_fails_on_each_kind_of_drift(string kind)
    {
        // Arrange
        using var fixture = AdblockFixture.Converged();
        fixture.Break(kind);

        // Act
        var result = await fixture.Run("verify");

        // Assert
        result.ShouldNotLeakSecrets();
        result.Exit.ShouldBe(1);
        result.Report!.Drift().ShouldContain(kind);
        fixture.Server.Writes.ShouldBe(["user/login"]);
    }

    [Fact]
    public async Task Blocking_enabled_with_no_loaded_zone_fails_and_separates_never_loaded_from_loaded_empty()
    {
        // Arrange
        using var never = AdblockFixture.Converged();
        never.Server.Zones = 0;
        never.Server.NextUpdate = "0001-01-02T00:00:00";
        using var empty = AdblockFixture.Converged();
        empty.Server.Zones = 0;

        var first = await never.Run("verify");
        first.ShouldNotLeakSecrets();

        // Act
        var second = await empty.Run("verify");

        // Assert
        second.ShouldNotLeakSecrets();
        first.Exit.ShouldBe(1);
        first.Report!.Proof("block_lists_never_loaded").ShouldBe(["https://lists.example.test/ads.txt?<query omitted>"]);
        first.Report!.Proof("block_lists_empty").ShouldBeEmpty();
        second.Exit.ShouldBe(1);
        second.Report!.Proof("block_lists_empty").ShouldBe(["https://lists.example.test/ads.txt?<query omitted>"]);
        second.Report!.Proof("block_lists_never_loaded").ShouldBeEmpty();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("not a date")]
    public async Task A_missing_or_unparseable_update_stamp_is_not_evidence_of_a_download(string? stamp)
    {
        // Arrange
        using var fixture = AdblockFixture.Converged();
        fixture.Server.Zones = 0;
        fixture.Server.NextUpdate = stamp;

        // Act
        var result = await fixture.Run("verify");

        // Assert
        result.ShouldNotLeakSecrets();
        result.Exit.ShouldBe(1);
        result.Report!.Proof("block_lists_never_loaded").ShouldHaveSingleItem();
    }

    [Fact]
    public async Task A_declared_allow_name_that_does_not_resolve_fails_verification()
    {
        // Arrange
        using var fixture = AdblockFixture.Converged();
        fixture.Server.Missing.Add("media.example.test");

        // Act
        var result = await fixture.Run("verify");

        // Assert
        result.ShouldNotLeakSecrets();
        result.Exit.ShouldBe(1);
        result.Report!.Proof("failed_fqdns").ShouldBe(["media.example.test"]);
    }

    [Fact]
    public async Task An_allow_name_that_answers_only_the_sinkhole_fails_verification()
    {
        // Arrange
        using var fixture = AdblockFixture.Converged();
        fixture.Server.Allowed.Remove("shop.example.test");
        fixture.Server.Blocked.Add("shop.example.test");

        // Act
        var result = await fixture.Run("verify");

        // Assert
        result.ShouldNotLeakSecrets();
        result.Exit.ShouldBe(1);
        result.Report!.Proof("failed_fqdns").ShouldBe(["shop.example.test"]);
    }

    [Fact]
    public async Task A_probe_that_still_resolves_while_a_list_is_loaded_means_blocking_does_not_block()
    {
        // Arrange
        using var fixture = AdblockFixture.Converged();
        fixture.Server.Listed.Remove("ads.example.test");

        // Act
        var result = await fixture.Run("verify");

        // Assert
        result.ShouldNotLeakSecrets();
        result.Exit.ShouldBe(1);
        result.Report!.Proof("blocking_not_enforced").ShouldBe(["ads.example.test"]);
        result.Report!.Drift().ShouldBeEmpty();
    }

    [Theory]
    [InlineData("NxDomain")]
    [InlineData("CustomAddress")]
    public async Task The_probe_shape_follows_the_configured_blocking_type(string type)
    {
        // Arrange
        using var fixture = AdblockFixture.Converged();
        fixture.Server.Type = type;
        var declaration = AdblockFixture.Declaration.Replace("type: AnyAddress", "type: " + type, StringComparison.Ordinal);

        // Act
        var result = await fixture.Run("verify", declaration);

        // Assert
        result.ShouldNotLeakSecrets();
        result.Exit.ShouldBe(0, result.Error);
        result.Report!["resolution_proof"]!["blocked_probe"]!["looks_blocked"]!.GetValue<bool>().ShouldBeTrue();
    }

    [Fact]
    public async Task A_design_only_declaration_without_blocking_reports_live_state_and_asserts_nothing()
    {
        // Arrange
        using var fixture = new AdblockFixture();
        var declaration = AdblockFixture.Declaration.Replace("mode: enforce", "mode: design_only", StringComparison.Ordinal)
            .Replace("enabled: true", "enabled: false", StringComparison.Ordinal);

        // Act
        var result = await fixture.Run("verify", declaration);

        // Assert
        result.ShouldNotLeakSecrets();
        result.Exit.ShouldBe(0, result.Error);
        result.Report!["assertion_mode"]!.GetValue<string>().ShouldBe("report_only");
        result.Report["mode"]!.GetValue<string>().ShouldBe("design_only");
        result.Report!.Values("allow_fqdns", "missing").ShouldBe(["media.example.test", "shop.example.test"]);
        result.Report["resolution_proof"]!["blocked_probe"]!.ShouldBeNull();
    }

    [Fact]
    public async Task Out_of_band_urls_fail_verification_even_without_declared_blocking()
    {
        // Arrange
        using var fixture = new AdblockFixture();
        fixture.Server.Urls.Add("https://rogue.example.test/list.txt");
        var declaration = AdblockFixture.Declaration.Replace("enabled: true", "enabled: false", StringComparison.Ordinal);

        // Act
        var result = await fixture.Run("verify", declaration);

        // Assert
        result.ShouldNotLeakSecrets();
        result.Exit.ShouldBe(1);
        result.Report!.Drift().ShouldBe(["unexpected_blocklist_urls"]);
    }

    [Fact]
    public async Task Undeclared_zone_entries_are_reported_but_are_not_drift()
    {
        // Arrange
        using var fixture = AdblockFixture.Converged();
        fixture.Server.Allowed.UnionWith(["extra.example.test", "deep.sub.tree.example.test"]);
        fixture.Server.Blocked.Add("old.example.test");

        // Act
        var result = await fixture.Run("verify");

        // Assert
        result.ShouldNotLeakSecrets();
        result.Exit.ShouldBe(0, result.Error);
        result.Report!.Values("allow_fqdns", "unmanaged").ShouldBe(["deep.sub.tree.example.test", "extra.example.test"]);
        result.Report!.Values("block_fqdns", "unmanaged").ShouldBe(["old.example.test"]);
    }

    [Fact]
    public async Task A_wrong_credential_fails_without_changing_state_and_a_retry_succeeds()
    {
        // Arrange
        using var fixture = AdblockFixture.Converged();

        var refused = await fixture.Run("verify", password: "wrong-password");
        refused.ShouldNotLeakSecrets();
        var requestsAfterRefusal = fixture.Server.Requests.Select(request => request.Path).ToArray();

        // Act
        var retried = await fixture.Run("verify");

        // Assert
        retried.ShouldNotLeakSecrets();
        refused.ShouldRefuse("did not confirm");
        requestsAfterRefusal.ShouldBe(["user/login"]);
        retried.Exit.ShouldBe(0);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public async Task A_missing_credential_stops_before_the_first_request(string? password)
    {
        // Arrange
        using var fixture = new AdblockFixture();

        // Act
        var result = await fixture.Run("verify", password: password);

        // Assert
        result.ShouldNotLeakSecrets();
        result.Exit.ShouldBe(2);
        fixture.Reads.ShouldBe(["TECHNITIUM_TEST_PASSWORD"]);
        fixture.Server.Requests.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("settings/get", """{"status":"ok","response":[]}""")]
    [InlineData("settings/get", """{"status":"ok","response":{"enableBlocking":"yes"}}""")]
    [InlineData("settings/get", """{"status":"ok","response":{"blockListUrls":"https://x.test"}}""")]
    [InlineData("settings/get", """{"status":"ok","response":{"blockListUrls":[1]}}""")]
    [InlineData("settings/get", """{"status":"ok","response":{"blockingType":7}}""")]
    [InlineData("settings/get", """{"status":"error"}""")]
    [InlineData("settings/get", "not json")]
    [InlineData("dashboard/stats/get", """{"status":"ok","response":{}}""")]
    [InlineData("dashboard/stats/get", """{"status":"ok","response":{"stats":{"blockListZones":"many"}}}""")]
    [InlineData("allowed/list", """{"status":"ok","response":{"domain":"","zones":"x"}}""")]
    [InlineData("allowed/list", """{"status":"ok","response":"x"}""")]
    [InlineData("dnsClient/resolve", """{"status":"ok","response":{}}""")]
    [InlineData("dnsClient/resolve", """{"status":"ok","response":{"result":{"RCODE":"NoError","Answer":"x"}}}""")]
    public async Task A_malformed_native_response_fails_closed_without_a_write(string path, string body)
    {
        // Arrange
        using var fixture = AdblockFixture.Converged();
        fixture.Server.Overrides[path] = (HttpStatusCode.OK, body);

        // Act
        var result = await fixture.Run("verify");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldRefuse("did not confirm");
        fixture.ShouldHaveOnlySignedInAndOut();
    }

    [Fact]
    public async Task A_server_error_fails_closed()
    {
        // Arrange
        using var fixture = new AdblockFixture();
        fixture.Server.Overrides["settings/get"] = (HttpStatusCode.InternalServerError, "private upstream error");

        // Act
        var result = await fixture.Run("plan");

        // Assert
        result.ShouldNotLeakSecrets();
        result.Exit.ShouldBe(2);
        result.Error.ShouldNotContain("private upstream", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_zone_listing_that_repeats_a_node_terminates()
    {
        // Arrange
        using var fixture = new AdblockFixture();
        fixture.Server.Overrides["allowed/list"] = (HttpStatusCode.OK, """{"status":"ok","response":{"domain":"","zones":["a.test"],"records":[]}}""");

        // Act
        var result = await fixture.Run("plan");

        // Assert
        result.ShouldNotLeakSecrets();
        result.Exit.ShouldBe(0);
    }
}
