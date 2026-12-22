using static SharedKernel.Inventory.Tool.Tests.Component.AccessPolicyEdits;
using static SharedKernel.Inventory.Tool.Tests.Component.AccessPolicySites;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Proves both directions for what the standby host publishes: each declared bind is read back, and each published bind needs an entry.</summary>
public sealed class StandbyAccessTests
{
    [Fact]
    public async Task A_host_whose_binds_all_match_passes_and_a_bare_port_means_every_address()
    {
        // Arrange
        using var f = new AccessPolicyFixture();
        f.Write("launchd/daemon.plist", DaemonPlist);

        // Act
        var result = await f.Standby(StandbyDeclaration(), StandbyObservation());

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(0, result.Output);
        result.Output.ShouldContain("OK policy proxy_http stacks[proxy].env.PROXY_HTTP_BIND: bind=0.0.0.0:80 tls=none remoteHumanAccess=vpn_only publicIngress=disabled", StringComparison.Ordinal);
        result.Output.ShouldContain("OK policy node node_bind: bind=192.0.2.9:9100", StringComparison.Ordinal);
        result.Output.ShouldContain("OK policy daemon launchd/daemon.plist: bind=192.0.2.9:7000", StringComparison.Ordinal);
        result.Output.ShouldContain("OK coverage watch:WATCH_BIND2", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_bind_that_drifted_from_its_declaration_fails_and_names_both()
    {
        // Arrange
        using var f = new AccessPolicyFixture();
        var observation = StandbyObservation();
        Environment(observation, "proxy")["PROXY_HTTPS_BIND"] = "192.0.2.9:4443";

        // Act
        var result = await f.Standby(StandbyDeclaration(), observation);

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldFailVerificationReporting("FAIL policy proxy_https stacks[proxy].env.PROXY_HTTPS_BIND: bind mismatch, actual=192.0.2.9:4443 expected=192.0.2.9:443");
    }

    [Fact]
    public async Task A_published_bind_with_no_entry_fails_in_the_other_direction()
    {
        // Arrange
        using var f = new AccessPolicyFixture();
        var observation = StandbyObservation();
        Environment(observation, "watch")["SNEAKY_BIND"] = "0.0.0.0:9999";
        Environment(observation, "watch")["SNEAKY_BIND12"] = ":9998";

        // Act
        var result = await f.Standby(StandbyDeclaration(), observation);

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldFailVerificationReporting("FAIL coverage watch:SNEAKY_BIND: bind=0.0.0.0:9999: published bind has no policy entry", "FAIL coverage watch:SNEAKY_BIND12: bind=:9998");
    }

    [Fact]
    public async Task A_name_that_ends_in_the_suffix_only_counts_when_digits_are_allowed_after_it()
    {
        // Arrange
        using var f = new AccessPolicyFixture();
        var declaration = StandbyDeclaration();
        declaration["bindKeys"]!.AsObject().Remove("numbered");

        // Act
        var result = await f.Standby(declaration, StandbyObservation());

        // Assert
        result.ShouldNotLeakSecrets();
        result.Output.ShouldNotContain("coverage watch:WATCH_BIND2", StringComparison.Ordinal);
        result.Output.ShouldContain("FAIL policy watch stacks[watch].env.WATCH_BIND2: no WATCH_BIND2 in the watch stack env", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("tls", "\"maybe\"", "tls must be one of [nas_proxy, none, own]")]
    [InlineData("tls", "5", "tls must be one of")]
    [InlineData("type", "\"webish\"", "type must be one of [browser, direct_protocol, metrics_scrape]")]
    [InlineData("remoteHumanAccess", "\"\"", "remoteHumanAccess and publicIngress are required")]
    [InlineData("publicIngress", "null", "remoteHumanAccess and publicIngress are required")]
    [InlineData("expectBind", "5", "expectBind must be the address that the surface is declared to bind")]
    public async Task An_entry_that_does_not_state_its_exposure_fails_before_its_bind_is_read(string field, string json, string message)
    {
        // Arrange
        using var f = new AccessPolicyFixture();
        var declaration = StandbyDeclaration();
        Set(Entry(declaration, "watch"), field, json);

        // Act
        var result = await f.Standby(declaration, StandbyObservation());

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldFailVerificationReporting($"FAIL policy watch: {message}");
    }

    [Fact]
    public async Task A_direct_protocol_states_why_and_a_browser_names_its_vhost_or_gives_a_reason()
    {
        // Arrange
        using var f = new AccessPolicyFixture();
        var declaration = StandbyDeclaration();
        Entry(declaration, "daemon").Remove("reason");
        Entry(declaration, "proxy_https").Remove("publishedAs");

        // Act
        var result = await f.Standby(declaration, StandbyObservation());

        // Assert
        result.ShouldNotLeakSecrets();
        result.Output.ShouldContain("FAIL policy daemon: type: direct_protocol needs a reason", StringComparison.Ordinal);
        result.Output.ShouldContain("FAIL policy proxy_https: type: browser needs publishedAs", StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_entry_that_is_not_a_mapping_or_names_no_source_fails()
    {
        // Arrange
        using var f = new AccessPolicyFixture();
        var declaration = StandbyDeclaration();
        declaration["policy"]!["watch"] = "oops";
        Entry(declaration, "node").Remove("variable");

        // Act
        var result = await f.Standby(declaration, StandbyObservation());

        // Assert
        result.ShouldNotLeakSecrets();
        result.Output.ShouldContain("FAIL policy watch: policy entry is not a mapping", StringComparison.Ordinal);
        result.Output.ShouldContain("FAIL policy node: entry names no stack, variable or file to read the bind from", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_variable_the_observation_lacks_or_that_drifted_fails()
    {
        // Arrange
        using var f = new AccessPolicyFixture();
        var observation = StandbyObservation();
        observation.Remove("variables");

        // Act, Assert
        var standbyRun = await f.Standby(StandbyDeclaration(), observation);
        standbyRun.ShouldNotLeakSecrets();
        standbyRun.Output.ShouldContain("FAIL policy node node_bind: the observation declares no variable node_bind", StringComparison.Ordinal);
        Set(observation, "variables", """{"node_bind": "0.0.0.0:9100"}""");
        var secondStandbyRun = await f.Standby(StandbyDeclaration(), observation);
        secondStandbyRun.ShouldNotLeakSecrets();
        secondStandbyRun.Output.ShouldContain("bind mismatch, actual=0.0.0.0:9100 expected=192.0.2.9:9100", StringComparison.Ordinal);
        Set(observation, "variables", """{"node_bind": 5}""");
        var thirdStandbyRun = await f.Standby(StandbyDeclaration(), observation);
        thirdStandbyRun.ShouldNotLeakSecrets();
        thirdStandbyRun.Output.ShouldContain("bind mismatch", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_stack_that_lacks_the_key_of_an_entry_fails()
    {
        // Arrange
        using var f = new AccessPolicyFixture();
        var declaration = StandbyDeclaration();
        Entry(declaration, "watch")["stack"] = "bare";

        // Act
        var result = await f.Standby(declaration, StandbyObservation());

        // Assert
        result.ShouldNotLeakSecrets();
        result.Output.ShouldContain("FAIL policy watch stacks[bare].env.WATCH_BIND2: no WATCH_BIND2 in the bare stack env", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_listen_flag_in_the_template_that_changed_fails_and_a_template_with_no_flag_trusts_the_declaration()
    {
        // Arrange
        using var f = new AccessPolicyFixture();
        f.Write("launchd/daemon.plist", "<plist><string>--listen=192.0.2.9:7001</string></plist>");

        // Act, Assert
        var standbyRun = await f.Standby(StandbyDeclaration(), StandbyObservation());
        standbyRun.ShouldNotLeakSecrets();
        standbyRun.Output.ShouldContain("FAIL policy daemon launchd/daemon.plist: bind mismatch, actual=192.0.2.9:7001 expected=192.0.2.9:7000", StringComparison.Ordinal);
        f.Write("launchd/daemon.plist", "<plist><string>--other=1</string></plist>");
        var secondStandbyRun = await f.Standby(StandbyDeclaration(), StandbyObservation());
        secondStandbyRun.ShouldNotLeakSecrets();
        secondStandbyRun.Output.ShouldContain("OK policy daemon launchd/daemon.plist", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("missing/daemon.plist", "no file at missing/daemon.plist")]
    [InlineData("launchd", "launchd could not be read: The file cannot be read.")]
    [InlineData("../daemon.plist", "file must be a relative path below the declaration")]
    public async Task A_template_that_is_missing_or_outside_the_declaration_fails(string file, string message)
    {
        // Arrange
        using var f = new AccessPolicyFixture();
        var declaration = StandbyDeclaration();
        Entry(declaration, "daemon")["file"] = file;

        // Act
        var result = await f.Standby(declaration, StandbyObservation());

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldFailVerificationReporting(message);
    }

    [Fact]
    public async Task A_template_without_a_flag_name_fails()
    {
        // Arrange
        using var f = new AccessPolicyFixture();
        var declaration = StandbyDeclaration();
        Entry(declaration, "daemon").Remove("listenFlag");

        // Act, Assert
        var standbyRun = await f.Standby(declaration, StandbyObservation());
        standbyRun.ShouldNotLeakSecrets();
        standbyRun.Output.ShouldContain("listenFlag must name the flag that sets the listen address", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_value_that_is_not_an_address_or_sits_under_a_credential_name_is_never_printed()
    {
        // Arrange
        using var f = new AccessPolicyFixture();
        var observation = StandbyObservation();
        Set(observation, "variables", """{"node_bind": "fixture-token", "api_token": "fixture-token"}""");
        var declaration = StandbyDeclaration();
        Entry(declaration, "node")["variable"] = "api_token";

        // Act
        var hidden = await f.Standby(declaration, observation);

        // Assert
        hidden.ShouldNotLeakSecrets();
        hidden.Output.ShouldNotContain("fixture-token", StringComparison.Ordinal);
        Entry(declaration, "node")["variable"] = "node_bind";
        var shown = await f.Standby(declaration, observation);
        shown.ShouldNotLeakSecrets();
        shown.Output.ShouldContain("actual=<not an address>", StringComparison.Ordinal);
        shown.Output.ShouldNotContain("fixture-token", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("10.0.0.1:80")]
    [InlineData("[::1]:80")]
    [InlineData("*:80")]
    [InlineData("localhost:80")]
    [InlineData(":80")]
    public async Task An_address_in_any_usual_form_is_printed(string bind)
    {
        // Arrange
        ArgumentNullException.ThrowIfNull(bind);
        using var f = new AccessPolicyFixture();
        var observation = StandbyObservation();
        Environment(observation, "watch")["WATCH_BIND2"] = bind;

        // Act
        var result = await f.Standby(StandbyDeclaration(), observation);

        // Assert
        result.ShouldNotLeakSecrets();
        result.Output.ShouldContain($"actual={(bind.StartsWith(':', StringComparison.Ordinal) ? "0.0.0.0" + bind : bind)}", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("1", "<not an address>")]
    [InlineData("[::1", "<not an address>")]
    [InlineData("[::1]x", "<not an address>")]
    [InlineData("a:b:c", "<not an address>")]
    [InlineData("10.0.0.1:99999999", "<not an address>")]
    [InlineData("host.example.test:80", "<not an address>")]
    public async Task A_value_that_only_resembles_an_address_is_not_printed(string bind, string shown)
    {
        // Arrange
        using var f = new AccessPolicyFixture();
        var observation = StandbyObservation();
        Environment(observation, "watch")["WATCH_BIND2"] = bind;

        // Act
        var result = await f.Standby(StandbyDeclaration(), observation);

        // Assert
        result.ShouldNotLeakSecrets();
        result.Output.ShouldContain($"actual={shown}", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("""{"version": 1, "stacks": [{"name": "a"}, {"name": "a"}]}""", "A stack name must be unique.")]
    [InlineData("""{"version": 1, "stacks": [{"name": "a", "env": []}]}""", "A stack's env must be a mapping.")]
    [InlineData("""{"version": 1}""", "The observation lacks 'stacks'.")]
    [InlineData("""{"version": 3, "stacks": []}""", "Only version 1 of the observation is supported.")]
    [InlineData("""{"version": "1", "stacks": []}""", "Only version 1 of the observation is supported.")]
    public async Task A_standby_observation_that_cannot_be_trusted_is_refused(string observation, string message)
    {
        // Arrange
        using var f = new AccessPolicyFixture();

        // Act
        var result = await f.RunText("standby", YamlWriter.Write(StandbyDeclaration()), observation);

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldBeRefusedReporting("Invalid standby observation: " + message);
    }

    [Theory]
    [InlineData("tlsModes", "[]", "tlsModes must name at least one value.")]
    [InlineData("bindKeys", """{"numbered": true}""", "bindKeys lacks 'suffix'.")]
    [InlineData("policy", "{}", "The declaration has no policy entries, so nothing would be proven.")]
    public async Task A_standby_declaration_that_cannot_be_applied_is_refused(string name, string json, string message)
    {
        // Arrange
        using var f = new AccessPolicyFixture();
        var declaration = StandbyDeclaration();
        Set(declaration, name, json);

        // Act
        var result = await f.Standby(declaration, StandbyObservation());

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldBeRefusedReporting($"Invalid access policy declaration: {message}");
    }

    [Fact]
    public async Task A_standby_entry_with_an_unknown_name_is_refused()
    {
        // Arrange
        using var f = new AccessPolicyFixture();
        var declaration = StandbyDeclaration();
        Entry(declaration, "watch")["plist"] = "x";

        // Act, Assert
        var standbyRun = await f.Standby(declaration, StandbyObservation());
        standbyRun.ShouldNotLeakSecrets();
        standbyRun.Output.ShouldContain("A policy entry has the unknown name 'plist'.", StringComparison.Ordinal);
    }
}
