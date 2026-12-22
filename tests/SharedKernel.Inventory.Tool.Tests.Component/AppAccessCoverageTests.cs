using System.Text.Json.Nodes;
using static SharedKernel.Inventory.Tool.Tests.Component.AccessPolicyEdits;
using static SharedKernel.Inventory.Tool.Tests.Component.AccessPolicySites;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Proves the observed-but-not-declared direction: a published address nobody declared, and a host-networked app nobody pinned, both fail.</summary>
public sealed class AppAccessCoverageTests
{
    [Fact]
    public async Task A_published_address_with_no_entry_fails_with_the_rule_that_requires_one()
    {
        // Arrange
        using var f = new AccessPolicyFixture();
        var observation = AppsObservation();
        Set(Values(observation, "web")["network"]!.AsObject(), "extra_port", """{"bind_mode": "published", "host_ips": ["0.0.0.0"]}""");

        // Act
        var result = await f.Apps(AppsDeclaration(), observation);

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(1);
        result.Output.ShouldContain("FAIL coverage web: path=network.extra_port.host_ips: published addresses have no policy entry (rule-10)", StringComparison.Ordinal);
        result.Output.ShouldContain("OK coverage web: path=network.web_port.host_ips", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_port_with_no_mode_fails_closed_as_published_and_an_exposed_one_is_skipped()
    {
        // Arrange
        using var f = new AccessPolicyFixture();
        var observation = AppsObservation();
        Set(Values(observation, "web")["network"]!.AsObject(), "extra_port", """{"host_ips": []}""");

        // Act
        var result = await f.Apps(AppsDeclaration(), observation);

        // Assert
        result.ShouldNotLeakSecrets();
        result.Output.ShouldContain("FAIL coverage web: path=network.extra_port.host_ips", StringComparison.Ordinal);
        result.Output.ShouldNotContain("https_port", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_published_address_inside_a_list_is_found_by_its_index()
    {
        // Arrange
        using var f = new AccessPolicyFixture();
        var observation = AppsObservation();
        Values(observation, "dns")["ports"]!.AsArray().Add((JsonNode?)JsonNode.Parse("""{"host_ips": ["0.0.0.0"]}"""));

        // Act
        var result = await f.Apps(AppsDeclaration(), observation);

        // Assert
        result.ShouldNotLeakSecrets();
        result.Output.ShouldContain("FAIL coverage dns: path=ports.2.host_ips", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_name_and_an_index_are_different_steps_of_a_path()
    {
        // Arrange
        using var f = new AccessPolicyFixture();
        var declaration = AppsDeclaration();
        Set(Entry(declaration, "dns_udp"), "path", """["ports", "1", "host_ips"]""");

        // Act
        var result = await f.Apps(declaration, AppsObservation());

        // Assert
        result.ShouldNotLeakSecrets();
        result.Output.ShouldContain("FAIL coverage dns: path=ports.1.host_ips", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_host_networked_app_with_no_pinning_entry_fails_so_that_deleting_its_ports_cannot_delete_the_guard()
    {
        // Arrange
        using var f = new AccessPolicyFixture();
        var declaration = AppsDeclaration();
        declaration["policy"]!.AsObject().Remove("probe_scrape");

        // Act
        var result = await f.Apps(declaration, AppsObservation());

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(1);
        result.Output.ShouldContain("FAIL host-network probe: probe runs on the host network with no pinnedBy policy entry: its listeners are pinned by nothing this check can read", StringComparison.Ordinal);
        result.Output.ShouldContain("OK host-network resolver", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_host_networked_entry_that_only_states_every_address_still_needs_a_pinning_entry()
    {
        // Arrange
        using var f = new AccessPolicyFixture();
        var declaration = AppsDeclaration();
        Entry(declaration, "resolver_admin").Remove("pinnedBy");
        Entry(declaration, "resolver_admin")["everyAddressReason"] = "a resolver must answer on every address";

        // Act
        var result = await f.Apps(declaration, AppsObservation());

        // Assert
        result.ShouldNotLeakSecrets();
        result.Output.ShouldContain("OK policy resolver_admin", StringComparison.Ordinal);
        result.Output.ShouldContain("FAIL host-network resolver", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Coverage_names_no_reference_when_the_site_declares_none()
    {
        // Arrange
        using var f = new AccessPolicyFixture();
        var declaration = AppsDeclaration();
        declaration.Remove("references");
        declaration.Remove("tiers");
        declaration.Remove("resilienceTier");
        declaration.Remove("placements");
        declaration.Remove("placement");
        declaration.Remove("dataRoot");
        var observation = AppsObservation();
        Set(Values(observation, "web")["network"]!.AsObject(), "extra_port", """{"host_ips": []}""");

        // Act
        var result = await f.Apps(declaration, observation);

        // Assert
        result.ShouldNotLeakSecrets();
        result.Output.ShouldContain("published addresses have no policy entry", StringComparison.Ordinal);
        result.Output.ShouldNotContain("(rule-", StringComparison.Ordinal);
        result.Output.ShouldNotContain("tier ", StringComparison.Ordinal);
        result.Output.ShouldNotContain("placement ", StringComparison.Ordinal);
    }
}
