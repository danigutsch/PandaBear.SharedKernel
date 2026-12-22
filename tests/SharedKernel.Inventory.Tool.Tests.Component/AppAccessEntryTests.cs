using static SharedKernel.Inventory.Tool.Tests.Component.AccessPolicyEdits;
using static SharedKernel.Inventory.Tool.Tests.Component.AccessPolicySites;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Proves the declared-but-not-observed direction for app entries: each declared exposure statement and each declared address list is read back.</summary>
public sealed class AppAccessEntryTests
{
    [Fact]
    public async Task A_site_whose_apps_all_match_passes_and_every_line_is_a_verdict()
    {
        // Arrange
        using var f = new AccessPolicyFixture();

        // Act
        var result = await f.Apps(AppsDeclaration(), AppsObservation());

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(0, result.Output);
        result.Output.ShouldContain("OK policy web_ui: app=web path=network.web_port.host_ips addresses=[0.0.0.0] remoteHumanAccess=vpn_only publicIngress=disabled", StringComparison.Ordinal);
        result.Output.ShouldContain("OK policy probe_scrape: app=probe host network, pinned to 192.0.2.5:9100", StringComparison.Ordinal);
        result.Output.ShouldContain("OK policy resolver_admin: app=resolver host network, pinned to 192.0.2.5:5380", StringComparison.Ordinal);
        result.Output.ShouldNotContain("FAIL", StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_address_that_differs_from_the_declared_one_fails_and_names_both()
    {
        // Arrange
        using var f = new AccessPolicyFixture();
        var observation = AppsObservation();
        Set(Values(observation, "web")["network"]!["web_port"]!.AsObject(), "host_ips", """["::"]""");

        // Act
        var result = await f.Apps(AppsDeclaration(), observation);

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(1);
        result.Output.ShouldContain("FAIL policy web_ui: app=web path=network.web_port.host_ips: address mismatch, actual=[::] expected=[0.0.0.0]", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("""{"ports": [{"host_ips": ["127.0.0.1"]}, {}]}""", "missing key at ports.1.host_ips")]
    [InlineData("""{"ports": [{"host_ips": ["127.0.0.1"]}]}""", "list index out of range at ports.1")]
    [InlineData("""{"ports": {"1": 1}}""", "expected list at ports")]
    [InlineData("""{"ports": [{"host_ips": ["127.0.0.1"]}, {"host_ips": "0.0.0.0"}]}""", "the resolved addresses value is not a list")]
    [InlineData("""{"ports": [{"host_ips": ["127.0.0.1"]}, 5]}""", "expected mapping at ports.1")]
    public async Task A_path_that_leads_nowhere_fails_with_the_place_where_it_stops(string values, string reason)
    {
        // Arrange
        using var f = new AccessPolicyFixture();
        var observation = AppsObservation();
        Set(App(observation, "dns"), "values", values);

        // Act
        var result = await f.Apps(AppsDeclaration(), observation);

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(1);
        result.Output.ShouldContain(reason, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_declared_app_that_was_not_observed_fails()
    {
        // Arrange
        using var f = new AccessPolicyFixture();
        var declaration = AppsDeclaration();
        Entry(declaration, "web_ui")["app"] = "ghost";

        // Act
        var result = await f.Apps(declaration, AppsObservation());

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(1);
        result.Output.ShouldContain("FAIL policy web_ui: app=ghost: app ghost not found in the observed apps", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("service type unknown", "web_ui", "type", "\"webish\"", "type must be one of [browser, direct_protocol, metrics_scrape]")]
    [InlineData("service type of another kind", "web_ui", "type", "5", "type must be one of")]
    [InlineData("direct protocol blank reason", "dns_udp", "reason", "\"   \"", "type: direct_protocol needs a reason: why this surface is not reached through the ingress")]
    [InlineData("browser blank name", "web_ui", "publishedAs", "\" \"", "type: browser needs publishedAs (the name that serves it) or a reason why it is served at no name")]
    [InlineData("app is not text", "web_ui", "app", "5", "app must be a non-empty string")]
    [InlineData("app is empty", "web_ui", "app", "\"\"", "app must be a non-empty string")]
    public async Task An_entry_that_does_not_state_what_it_is_fails_with_the_reason_it_is_needed(string why, string entry, string field, string json, string message)
    {
        // Arrange
        using var f = new AccessPolicyFixture();
        var declaration = AppsDeclaration();
        Set(Entry(declaration, entry), field, json);

        // Act
        var result = await f.Apps(declaration, AppsObservation());

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(1, why);
        result.Output.ShouldContain(message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Missing_statements_fail_and_a_browser_entry_may_state_a_reason_instead_of_a_name()
    {
        // Arrange
        using var f = new AccessPolicyFixture();
        var declaration = AppsDeclaration();
        Entry(declaration, "web_ui").Remove("publishedAs");

        // Act
        var named = await f.Apps(declaration, AppsObservation());

        // Assert
        named.ShouldNotLeakSecrets();
        named.ExitCode.ShouldBe(1);
        named.Output.ShouldContain("publishedAs", StringComparison.Ordinal);
        Entry(declaration, "web_ui")["reason"] = "the ingress itself, served at no name";
        var exempted = await f.Apps(declaration, AppsObservation());
        exempted.ShouldNotLeakSecrets();
        exempted.ExitCode.ShouldBe(0);
        Entry(declaration, "dns_udp").Remove("reason");
        var unreasoned = await f.Apps(declaration, AppsObservation());
        unreasoned.ShouldNotLeakSecrets();
        unreasoned.Output.ShouldContain("FAIL policy dns_udp: app=dns: type: direct_protocol needs a reason", StringComparison.Ordinal);
        Entry(declaration, "dns_udp").Remove("type");
        var untyped = await f.Apps(declaration, AppsObservation());
        untyped.ShouldNotLeakSecrets();
        untyped.Output.ShouldContain("FAIL policy dns_udp: app=dns: type must be one of", StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_entry_with_a_path_or_an_expectation_of_the_wrong_shape_fails()
    {
        // Arrange
        using var f = new AccessPolicyFixture();
        var declaration = AppsDeclaration();
        Set(Entry(declaration, "web_ui"), "path", """["network", true]""");

        // Act, Assert
        var booleanSegment = await f.Apps(declaration, AppsObservation());
        booleanSegment.ShouldNotLeakSecrets();
        booleanSegment.Output.ShouldContain("path must be a list of names and indexes", StringComparison.Ordinal);
        Set(Entry(declaration, "web_ui"), "path", "\"network\"");
        var textPath = await f.Apps(declaration, AppsObservation());
        textPath.ShouldNotLeakSecrets();
        textPath.Output.ShouldContain("path must be a list of names and indexes", StringComparison.Ordinal);
        Set(Entry(declaration, "web_ui"), "path", """["network", "web_port", "host_ips"]""");
        Set(Entry(declaration, "web_ui"), "expect", "\"0.0.0.0\"");
        var textExpect = await f.Apps(declaration, AppsObservation());
        textExpect.ShouldNotLeakSecrets();
        textExpect.Output.ShouldContain("expect must be a list", StringComparison.Ordinal);
        Set(Entry(declaration, "web_ui"), "path", """["network", -1]""");
        var negativeIndex = await f.Apps(declaration, AppsObservation());
        negativeIndex.ShouldNotLeakSecrets();
        negativeIndex.ExitCode.ShouldBe(1);
    }

    [Fact]
    public async Task An_entry_that_is_not_a_mapping_fails_and_the_rest_are_still_judged()
    {
        // Arrange
        using var f = new AccessPolicyFixture();
        var declaration = AppsDeclaration();
        declaration["policy"]!["web_ui"] = "oops";

        // Act
        var result = await f.Apps(declaration, AppsObservation());

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(1);
        result.Output.ShouldContain("FAIL policy web_ui: policy entry is not a mapping", StringComparison.Ordinal);
        result.Output.ShouldContain("OK policy dns_udp", StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_address_that_is_not_an_address_is_never_printed()
    {
        // Arrange
        using var f = new AccessPolicyFixture();
        var observation = AppsObservation();
        Set(Values(observation, "web")["network"]!["web_port"]!.AsObject(), "host_ips", """["fixture-secret-value"]""");

        // Act
        var result = await f.Apps(AppsDeclaration(), observation);

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(1);
        result.Output.ShouldContain("actual=<not a list of addresses>", StringComparison.Ordinal);
        result.Output.ShouldNotContain("fixture-secret-value", StringComparison.Ordinal);
    }
}
