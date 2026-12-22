using System.Net;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Proves the enforce-only, additive, independently read back and retryable contract of <c>apply</c>.</summary>
public sealed class AdblockApplyTests
{
    [Fact]
    public async Task A_design_only_declaration_refuses_to_apply_before_any_credential_or_request()
    {
        // Arrange
        using var fixture = new AdblockFixture();
        var declaration = AdblockFixture.Declaration.Replace("mode: enforce", "mode: design_only", StringComparison.Ordinal);

        // Act
        var result = await fixture.Run("apply", declaration);

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldRefuse("apply refused");
        result.Error.ShouldContain("Review the verify output", StringComparison.Ordinal);
        fixture.ShouldNotHaveBeenContacted();
    }

    [Fact]
    public async Task Apply_converges_an_empty_server_then_reads_it_back_and_proves_resolution()
    {
        // Arrange
        using var fixture = new AdblockFixture();
        fixture.Server.Listed.UnionWith(["ads.example.test", "shop.example.test"]);

        // Act
        var result = await fixture.Run("apply");

        // Assert
        result.ShouldNotLeakSecrets();
        result.Exit.ShouldBe(0, result.Error);
        result.Report!.Actions("actions").ShouldBe(["set_blocking_settings", "add_allowed_domain:media.example.test", "add_allowed_domain:shop.example.test",
            "add_blocked_domain:tracker.example.test", "force_update_block_lists", "wait_for_block_lists"]);
        fixture.Server.Enabled.ShouldBeTrue();
        fixture.Server.Urls.ShouldBe(["https://lists.example.test/ads.txt?key=private-list-key"]);
        fixture.Server.Bypass.ShouldBe(["192.0.2.99"]);
        fixture.Server.Allowed.ShouldBe(["media.example.test", "shop.example.test"]);
        fixture.Server.Blocked.ShouldBe(["tracker.example.test"]);
        result.Report!["changes"]!.GetValue<int>().ShouldBe(0);
        fixture.Server.Requests.Count(request => request.Path == "settings/get").ShouldBe(2);
        fixture.Server.Requests.Where(request => request.Path == "settings/set").ShouldHaveSingleItem().Form["blockListUrls"].ShouldBe("https://lists.example.test/ads.txt?key=private-list-key");
    }

    [Fact]
    public async Task A_second_apply_changes_nothing()
    {
        // Arrange
        using var fixture = AdblockFixture.Converged();

        // Act
        var result = await fixture.Run("apply");

        // Assert
        result.ShouldNotLeakSecrets();
        result.Exit.ShouldBe(0, result.Error);
        result.Report!.Actions("actions").ShouldBeEmpty();
        fixture.Server.Writes.ShouldBe(["user/login"]);
    }

    [Fact]
    public async Task Apply_never_removes_an_undeclared_zone_entry_but_replaces_undeclared_urls_and_bypass_entries()
    {
        // Arrange
        using var fixture = AdblockFixture.Converged();
        fixture.Server.Allowed.Add("extra.example.test");
        fixture.Server.Blocked.Add("old.example.test");
        fixture.Server.Urls.Add("https://rogue.example.test/list.txt");
        fixture.Server.Bypass.Add("192.0.2.200");

        // Act
        var result = await fixture.Run("apply");

        // Assert
        result.ShouldNotLeakSecrets();
        result.Exit.ShouldBe(0, result.Error);
        fixture.Server.Allowed.ShouldContain("extra.example.test");
        fixture.Server.Blocked.ShouldContain("old.example.test");
        fixture.Server.Urls.ShouldBe(["https://lists.example.test/ads.txt?key=private-list-key"]);
        fixture.Server.Bypass.ShouldBe(["192.0.2.99"]);
        fixture.Server.Writes.Where(path => path.EndsWith("/delete", StringComparison.Ordinal) || path.EndsWith("/remove", StringComparison.Ordinal)).ShouldBeEmpty();
    }

    [Fact]
    public async Task Apply_waits_for_the_download_it_forces_and_pauses_between_polls()
    {
        // Arrange
        using var fixture = new AdblockFixture();
        fixture.Server.Listed.UnionWith(["ads.example.test", "shop.example.test"]);
        fixture.Server.DownloadPolls = 3;

        // Act
        var result = await fixture.Run("apply");

        // Assert
        result.ShouldNotLeakSecrets();
        result.Exit.ShouldBe(0, result.Error);
        fixture.Delays.ShouldBe([TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(5)]);
    }

    [Fact]
    public async Task Apply_fails_when_the_forced_download_never_loads_a_list()
    {
        // Arrange
        using var fixture = new AdblockFixture();
        fixture.Server.Listed.UnionWith(["ads.example.test", "shop.example.test"]);
        fixture.Server.DownloadYields = 0;

        // Act
        var result = await fixture.Run("apply");

        // Assert
        result.ShouldNotLeakSecrets();
        result.Exit.ShouldBe(1);
        fixture.Delays.Count.ShouldBe(35);
        result.Report!["actions"]!.AsArray().Last()!["block_list_zone_count"]!.GetValue<int>().ShouldBe(0);
        result.Report!.Proof("block_lists_never_loaded").ShouldHaveSingleItem();
    }

    [Fact]
    public async Task An_acknowledged_but_ineffective_update_fails_the_independent_readback()
    {
        // Arrange
        using var fixture = AdblockFixture.Converged();
        fixture.Break("missing_allow_fqdns");
        fixture.Break("blocking_disabled_live");
        fixture.Server.IgnoreSettings = true;

        // Act
        var result = await fixture.Run("apply");

        // Assert
        result.ShouldNotLeakSecrets();
        result.Exit.ShouldBe(1);
        result.Report!.Drift().ShouldBe(["blocking_disabled_live"]);
        fixture.Server.Allowed.ShouldContain("media.example.test");
    }

    [Fact]
    public async Task A_failed_apply_changes_what_it_reached_and_a_retry_completes_it()
    {
        // Arrange
        using var fixture = new AdblockFixture();
        fixture.Server.Listed.UnionWith(["ads.example.test", "shop.example.test"]);
        fixture.Server.Overrides["blocked/add"] = (HttpStatusCode.InternalServerError, "private upstream error");

        var failed = await fixture.Run("apply");
        failed.ShouldNotLeakSecrets();
        fixture.Server.Overrides.Clear();

        // Act
        var retried = await fixture.Run("apply");

        // Assert
        retried.ShouldNotLeakSecrets();
        failed.Exit.ShouldBe(2);
        failed.Error.ShouldNotContain("private upstream", StringComparison.Ordinal);
        failed.Report!.ShouldBeNull();
        retried.Exit.ShouldBe(0, retried.Error);
        retried.Report!.Actions("actions").ShouldBe(["add_blocked_domain:tracker.example.test", "force_update_block_lists", "wait_for_block_lists"]);
        fixture.Server.Blocked.ShouldBe(["tracker.example.test"]);
    }

    [Fact]
    public async Task A_wrong_credential_changes_nothing_and_a_retry_succeeds()
    {
        // Arrange
        using var fixture = new AdblockFixture();
        fixture.Server.Listed.UnionWith(["ads.example.test", "shop.example.test"]);

        var refused = await fixture.Run("apply", password: "wrong-password");
        refused.ShouldNotLeakSecrets();
        var stateAfterRefusal = (fixture.Server.Enabled, fixture.Server.Allowed.Count, fixture.Server.Blocked.Count);

        // Act
        var retried = await fixture.Run("apply");

        // Assert
        retried.ShouldNotLeakSecrets();
        refused.Exit.ShouldBe(2);
        stateAfterRefusal.ShouldBe((false, 0, 0));
        retried.Exit.ShouldBe(0, retried.Error);
    }

    [Fact]
    public async Task Rolling_back_with_blocking_off_and_no_urls_clears_the_server_without_a_download()
    {
        // Arrange
        using var fixture = AdblockFixture.Converged();
        var declaration = AdblockFixture.Declaration.Replace("enabled: true", "enabled: false", StringComparison.Ordinal)
            .Replace("""
                    - https://lists.example.test/ads.txt?key=private-list-key
                """, "", StringComparison.Ordinal).Replace("blocklistUrls:", "blocklistUrls: []", StringComparison.Ordinal)
            .Replace("bypass: [192.0.2.99]", "bypass: []", StringComparison.Ordinal);

        // Act
        var result = await fixture.Run("apply", declaration);

        // Assert
        result.ShouldNotLeakSecrets();
        result.Exit.ShouldBe(0, result.Error);
        fixture.Server.Enabled.ShouldBeFalse();
        fixture.Server.Urls.ShouldBeEmpty();
        fixture.Server.Bypass.ShouldBeEmpty();
        fixture.Server.Requests.Where(request => request.Path == "settings/set").ShouldHaveSingleItem().Form["blockListUrls"].ShouldBe("false");
        fixture.Server.Requests.Select(request => request.Path).ShouldNotContain("settings/forceUpdateBlockLists");
    }
}
