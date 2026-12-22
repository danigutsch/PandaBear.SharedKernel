using static SharedKernel.Inventory.Tool.Tests.Component.AccessPolicyEdits;
using static SharedKernel.Inventory.Tool.Tests.Component.AccessPolicySites;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Proves that the listener pin of a host-networked app is read back out of the file that applies it, and never taken on trust.</summary>
public sealed class AppAccessPinTests
{
    [Fact]
    public async Task An_entry_that_declares_a_path_for_a_host_networked_app_fails_because_the_addresses_are_not_applied()
    {
        // Arrange
        using var f = new AccessPolicyFixture();
        var declaration = AppsDeclaration();
        Set(Entry(declaration, "probe_scrape"), "path", """["ports", 0, "host_ips"]""");

        // Act
        var result = await f.Apps(declaration, AppsObservation());

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(1);
        result.Output.ShouldContain("app probe runs on the host network, so its published addresses are not applied; declare pinnedBy", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("[::]:9100")]
    [InlineData("0.0.0.0:9100")]
    [InlineData("*:9100")]
    [InlineData("[fd00::1]:9100")]
    public async Task A_wildcard_is_not_a_pin(string expected)
    {
        // Arrange
        using var f = new AccessPolicyFixture();
        var declaration = AppsDeclaration();
        Pin(declaration, "probe_scrape")["expected"] = expected;

        // Act
        var result = await f.Apps(declaration, AppsObservation());

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(1);
        result.Output.ShouldContain("is a wildcard, not a pin", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("\"\"")]
    [InlineData("\"  \"")]
    [InlineData("5")]
    public async Task An_empty_expectation_is_not_a_pin_because_the_app_reads_it_as_every_address(string json)
    {
        // Arrange
        using var f = new AccessPolicyFixture();
        var declaration = AppsDeclaration();
        Set(Pin(declaration, "probe_scrape"), "expected", json);

        // Act
        var result = await f.Apps(declaration, AppsObservation());

        // Assert
        result.ShouldNotLeakSecrets();
        result.Output.ShouldContain("probe: expected is empty, which the app reads as every address", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_pin_that_the_file_does_not_carry_fails_for_a_flag_and_for_a_variable()
    {
        // Arrange
        using var f = new AccessPolicyFixture();
        var declaration = AppsDeclaration();
        Pin(declaration, "probe_scrape")["expected"] = "192.0.2.99:9100";
        Pin(declaration, "resolver_admin")["expected"] = "192.0.2.99:5380";

        // Act
        var result = await f.Apps(declaration, AppsObservation());

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(1);
        result.Output.ShouldContain("probe: compose/probe.json passes --web.listen-address [192.0.2.5:9100], declared \"192.0.2.99:9100\"", StringComparison.Ordinal);
        result.Output.ShouldContain("resolver: LISTEN_ADDRESS is 192.0.2.5:5380, declared \"192.0.2.99:5380\"", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("192.0.2.5:9100", "[::]:9100")]
    [InlineData("[::]:9100", "192.0.2.5:9100")]
    public async Task A_second_listener_flag_opens_another_socket_beside_the_pin_whatever_the_order(string first, string second)
    {
        // Arrange
        using var f = new AccessPolicyFixture();
        f.Write("compose/probe.json", "{\"services\":{\"probe\":{\"command\":[\"--web.listen-address=" + first + "\",\"--web.listen-address=" + second + "\"]}}}");

        // Act
        var result = await f.Apps(AppsDeclaration(), AppsObservation());

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(1);
        result.Output.ShouldContain("[::]:9100", StringComparison.Ordinal);
        result.Output.ShouldContain("passes --web.listen-address", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_file_without_the_flag_or_the_variable_fails()
    {
        // Arrange
        using var f = new AccessPolicyFixture();
        f.Write("compose/probe.json", """{"services":{"probe":{"command":"--web.listen-address=192.0.2.5:9100"}}}""");
        f.Write("compose/resolver.json", """{"services":{"resolver":{"environment":{"OTHER":"x"}}}}""");

        // Act
        var result = await f.Apps(AppsDeclaration(), AppsObservation());

        // Assert
        result.ShouldNotLeakSecrets();
        result.Output.ShouldContain("probe: compose/probe.json passes no --web.listen-address argument", StringComparison.Ordinal);
        result.Output.ShouldContain("resolver: compose/resolver.json does not set LISTEN_ADDRESS", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_later_service_overrides_the_variable_of_an_earlier_one_as_the_composition_does()
    {
        // Arrange
        using var f = new AccessPolicyFixture();
        f.Write("compose/resolver.json", """{"services":{"a":{"environment":{"LISTEN_ADDRESS":"[::]:5380"}},"b":{"environment":{"LISTEN_ADDRESS":"192.0.2.5:5380"}},"c":5}}""");

        // Act, Assert
        var apps = await f.Apps(AppsDeclaration(), AppsObservation());
        apps.ShouldNotLeakSecrets();
        apps.ExitCode.ShouldBe(0);
    }

    [Fact]
    public async Task Naming_both_a_variable_and_a_flag_or_neither_is_not_a_pin()
    {
        // Arrange
        using var f = new AccessPolicyFixture();
        var declaration = AppsDeclaration();
        Pin(declaration, "probe_scrape")["env"] = "LISTEN_ADDRESS";

        // Act, Assert
        var bothNamed = await f.Apps(declaration, AppsObservation());
        bothNamed.ShouldNotLeakSecrets();
        bothNamed.Output.ShouldContain("probe: pinnedBy names both env and arg; one of them is not the pin", StringComparison.Ordinal);
        Pin(declaration, "probe_scrape").Remove("env");
        Pin(declaration, "probe_scrape").Remove("arg");
        var missingFile = await f.Apps(declaration, AppsObservation());
        missingFile.ShouldNotLeakSecrets();
        missingFile.Output.ShouldContain("pinnedBy needs file and one of env or arg", StringComparison.Ordinal);
        Entry(declaration, "probe_scrape")["pinnedBy"] = "x";
        var notMapping = await f.Apps(declaration, AppsObservation());
        notMapping.ShouldNotLeakSecrets();
        notMapping.Output.ShouldContain("pinnedBy must be a mapping of file, env or arg, expected", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("compose/nowhere.json", "probe: pinnedBy names compose/nowhere.json, which does not exist")]
    [InlineData("../elsewhere.json", "probe: pinnedBy names a file that is not a relative path below the declaration")]
    [InlineData("compose", "probe: compose could not be read: The file cannot be read.")]
    public async Task A_pin_file_that_is_missing_or_outside_the_declaration_fails(string file, string message)
    {
        // Arrange
        using var f = new AccessPolicyFixture();
        var declaration = AppsDeclaration();
        Pin(declaration, "probe_scrape")["file"] = file;

        // Act
        var result = await f.Apps(declaration, AppsObservation());

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(1);
        result.Output.ShouldContain(message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("services: [", "is not valid YAML")]
    [InlineData("- 1\n- 2", "is not a mapping")]
    public async Task A_pin_file_that_cannot_be_read_as_a_mapping_fails(string text, string message)
    {
        // Arrange
        using var f = new AccessPolicyFixture();
        f.Write("compose/probe.json", text);

        // Act
        var result = await f.Apps(AppsDeclaration(), AppsObservation());

        // Assert
        result.ShouldNotLeakSecrets();
        result.Output.ShouldContain(message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_pin_file_larger_than_one_mebibyte_or_not_text_fails_without_a_path()
    {
        // Arrange
        using var f = new AccessPolicyFixture();
        f.Write("compose/probe.json", new string('x', 1_048_577));

        // Act, Assert
        var oversized = await f.Apps(AppsDeclaration(), AppsObservation());
        oversized.ShouldNotLeakSecrets();
        oversized.Output.ShouldContain("The file is larger than 1 MiB.", StringComparison.Ordinal);
        File.WriteAllBytes(Path.Join(f.Directory, "compose/probe.json"), [0xFF, 0xFE, 0xFD]);
        var notUtf8 = await f.Apps(AppsDeclaration(), AppsObservation());
        notUtf8.ShouldNotLeakSecrets();
        notUtf8.Output.ShouldContain("The file is not UTF-8 text.", StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_empty_pin_file_has_no_services_and_so_proves_nothing()
    {
        // Arrange
        using var f = new AccessPolicyFixture();
        f.Write("compose/probe.json", string.Empty);

        // Act, Assert
        var noListenAddress = await f.Apps(AppsDeclaration(), AppsObservation());
        noListenAddress.ShouldNotLeakSecrets();
        noListenAddress.Output.ShouldContain("passes no --web.listen-address argument", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_listener_that_must_answer_on_every_address_is_declared_with_a_reason_and_never_without_one()
    {
        // Arrange
        using var f = new AccessPolicyFixture();
        var declaration = AppsDeclaration();
        Entry(declaration, "resolver_admin")["everyAddressReason"] = "a resolver must answer on every address";

        // Act
        var passing = await f.Apps(declaration, AppsObservation());

        // Assert
        passing.ShouldNotLeakSecrets();
        passing.ExitCode.ShouldBe(0, passing.Output);
        passing.Output.ShouldContain("host network, every address by declared design", StringComparison.Ordinal);
        Entry(declaration, "resolver_admin")["everyAddressReason"] = "  ";
        var blank = await f.Apps(declaration, AppsObservation());
        blank.ShouldNotLeakSecrets();
        blank.Output.ShouldContain("FAIL policy resolver_admin: app=resolver: everyAddressReason needs a reason", StringComparison.Ordinal);
        Entry(declaration, "resolver_admin")["everyAddressReason"] = true;
        var noReason = await f.Apps(declaration, AppsObservation());
        noReason.ShouldNotLeakSecrets();
        noReason.Output.ShouldContain("everyAddressReason needs a reason", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_value_under_a_name_that_looks_like_a_credential_is_never_printed()
    {
        // Arrange
        using var f = new AccessPolicyFixture();
        f.Write("compose/resolver.json", """{"services":{"resolver":{"environment":{"LISTEN_TOKEN":"fixture-token"}}}}""");
        f.Write("compose/probe.json", """{"services":{"probe":{"command":["--api-key=fixture-token"]}}}""");
        var declaration = AppsDeclaration();
        Pin(declaration, "resolver_admin")["env"] = "LISTEN_TOKEN";
        Pin(declaration, "probe_scrape")["arg"] = "--api-key";

        // Act
        var result = await f.Apps(declaration, AppsObservation());

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(1);
        result.Output.ShouldContain("LISTEN_TOKEN is a value that is not shown", StringComparison.Ordinal);
        result.Output.ShouldContain("--api-key a value that is not shown", StringComparison.Ordinal);
        result.Output.ShouldNotContain("fixture-token", StringComparison.Ordinal);
        Pin(declaration, "resolver_admin")["expected"] = "fixture-token";
        Pin(declaration, "probe_scrape")["expected"] = "fixture-token";
        var matching = await f.Apps(declaration, AppsObservation());
        matching.ShouldNotLeakSecrets();
        matching.Output.ShouldContain("pinned to a value that is not shown", StringComparison.Ordinal);
        matching.Output.ShouldNotContain("fixture-token", StringComparison.Ordinal);
    }
}
