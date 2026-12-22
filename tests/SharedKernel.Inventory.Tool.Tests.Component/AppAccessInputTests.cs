using static SharedKernel.Inventory.Tool.Tests.Component.AccessPolicyEdits;
using static SharedKernel.Inventory.Tool.Tests.Component.AccessPolicySites;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Proves that an app declaration or observation that cannot be trusted is refused completely, before any verdict is printed.</summary>
public sealed class AppAccessInputTests
{
    [Fact]
    public async Task A_declaration_without_policy_entries_is_refused_rather_than_passing_vacuously()
    {
        // Arrange
        using var f = new AccessPolicyFixture();
        var declaration = AppsDeclaration();
        declaration["policy"] = new System.Text.Json.Nodes.JsonObject();

        // Act
        var result = await f.Apps(declaration, AppsObservation());

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldRejectInput("Invalid access policy declaration: The declaration has no policy entries, so nothing would be proven.");
        result.Output.ShouldNotContain("OK", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("version: 2\n", "Only version 1 is supported.")]
    [InlineData("version: \"1\"\n", "Only version 1 is supported.")]
    [InlineData("", "The declaration lacks 'version'.")]
    public async Task A_declaration_of_another_version_or_without_one_is_refused(string replacement, string message)
    {
        // Arrange
        ArgumentNullException.ThrowIfNull(replacement);
        using var f = new AccessPolicyFixture();
        var declaration = YamlWriter.Write(AppsDeclaration()).Replace("version: 1\n", replacement, StringComparison.Ordinal);

        // Act
        var result = await f.RunText("apps", declaration, AppsObservation().ToJsonString());

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldRejectInput(message);
    }

    [Theory]
    [InlineData("extra: 1", "The declaration has the unknown name 'extra'.")]
    public async Task A_declaration_with_an_unknown_name_is_refused(string line, string message)
    {
        // Arrange
        using var f = new AccessPolicyFixture();

        // Act
        var result = await f.RunText("apps", YamlWriter.Write(AppsDeclaration()) + line + "\n", AppsObservation().ToJsonString());

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldRejectInput(message);
    }

    [Fact]
    public async Task A_declaration_with_unknown_or_missing_nested_names_is_refused()
    {
        // Arrange
        using var f = new AccessPolicyFixture();
        var entry = AppsDeclaration();
        Entry(entry, "web_ui")["surprise"] = 1;

        // Act, Assert
        var appsRun = await f.Apps(entry, AppsObservation());
        appsRun.ShouldNotLeakSecrets();
        appsRun.Output.ShouldContain("A policy entry has the unknown name 'surprise'.", StringComparison.Ordinal);
        var schema = AppsDeclaration();
        schema["schema"]!.AsObject().Remove("path");
        var secondAppsRun = await f.Apps(schema, AppsObservation());
        secondAppsRun.ShouldNotLeakSecrets();
        secondAppsRun.Output.ShouldContain("schema lacks 'path'.", StringComparison.Ordinal);
        var references = AppsDeclaration();
        references["references"]!.AsObject()["other"] = "x";
        var thirdAppsRun = await f.Apps(references, AppsObservation());
        thirdAppsRun.ShouldNotLeakSecrets();
        thirdAppsRun.Output.ShouldContain("references has the unknown name 'other'.", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("""{"rule": "sometimes"}""", "A service type rule must be none, reason or published-or-reason.")]
    [InlineData("{}", "serviceTypes must declare at least one type.")]
    [InlineData("[]", "serviceTypes must be a mapping.")]
    public async Task A_service_vocabulary_that_cannot_be_applied_is_refused(string json, string message)
    {
        // Arrange
        using var f = new AccessPolicyFixture();
        var declaration = AppsDeclaration();
        Set(declaration, "serviceTypes", json);

        // Act, Assert
        var appsRun = await f.Apps(declaration, AppsObservation());
        appsRun.ShouldNotLeakSecrets();
        appsRun.Output.ShouldContain(message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("tiers", "[]", "tiers must name at least one value.")]
    [InlineData("tiers", "{}", "tiers must be a list.")]
    [InlineData("placements", "{}", "placements must name at least one placement.")]
    [InlineData("placements", """{"a": "elsewhere"}""", "A placement rule must be free, travels, pinned or moved.")]
    [InlineData("dataRoot", "5", "dataRoot must be text.")]
    [InlineData("observed", "\"/etc/passwd\"", "observed must be a relative path")]
    [InlineData("observed", "\"../up.json\"", "observed must be a relative path")]
    [InlineData("observed", "5", "observed must be text.")]
    public async Task A_vocabulary_or_reference_that_cannot_be_applied_is_refused(string name, string json, string message)
    {
        // Arrange
        using var f = new AccessPolicyFixture();
        var declaration = AppsDeclaration();
        Set(declaration, name, json);

        // Act
        var result = await f.Apps(declaration, AppsObservation());

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldRejectInput(message);
    }

    [Fact]
    public async Task A_tier_or_placement_assignment_without_its_vocabulary_is_refused()
    {
        // Arrange
        using var f = new AccessPolicyFixture();
        var tiers = AppsDeclaration();
        tiers.Remove("tiers");

        // Act, Assert
        var appsRun = await f.Apps(tiers, AppsObservation());
        appsRun.ShouldNotLeakSecrets();
        appsRun.Output.ShouldContain("resilienceTier needs tiers", StringComparison.Ordinal);
        var placements = AppsDeclaration();
        placements.Remove("placements");
        var secondAppsRun = await f.Apps(placements, AppsObservation());
        secondAppsRun.ShouldNotLeakSecrets();
        secondAppsRun.Output.ShouldContain("placement and dataRoot need placements", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("a: &x 1\nb: !tag 2\n")]
    [InlineData("<<: {a: 1}\n")]
    [InlineData("a: 1\na: 2\n")]
    [InlineData("a: [\n")]
    public async Task A_declaration_that_is_ambiguous_or_outside_the_supported_syntax_is_refused(string tail)
    {
        // Arrange
        using var f = new AccessPolicyFixture();

        // Act
        var result = await f.RunText("apps", YamlWriter.Write(AppsDeclaration()) + tail, AppsObservation().ToJsonString());

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldRejectInput("Invalid access policy declaration:");
    }

    [Fact]
    public async Task An_alias_in_a_declaration_is_resolved_so_that_a_value_can_be_written_once()
    {
        // Arrange
        using var f = new AccessPolicyFixture();

        // Act
        var text = YamlWriter.Write(AppsDeclaration()).Replace("expect:\n      - \"0.0.0.0\"", "expect: &all\n      - \"0.0.0.0\"", StringComparison.Ordinal);
        var appsRun = await f.RunText("apps", text, AppsObservation().ToJsonString());

        // Assert
        appsRun.ShouldNotLeakSecrets();
        appsRun.ExitCode.ShouldBe(0);
    }

    [Fact]
    public async Task A_declaration_that_is_missing_or_too_large_is_refused_without_a_path()
    {
        // Arrange
        using var f = new AccessPolicyFixture();

        // Act
        var missing = await f.Raw("access-policy", "apps", "verify", "--site", Path.Join(f.Directory, "private-absent.yml"));

        // Assert
        missing.ShouldNotLeakSecrets();
        missing.ShouldRejectInput("Invalid access policy declaration: The file cannot be read.");
        var large = await f.RunText("apps", new string('#', 262_145), AppsObservation().ToJsonString());
        large.ShouldNotLeakSecrets();
        large.Output.ShouldContain("The declaration is larger than 256 KiB.", StringComparison.Ordinal);
        var binary = await f.Raw("access-policy", "apps", "verify", "--site", f.Directory);
        binary.ShouldNotLeakSecrets();
        binary.ExitCode.ShouldBe(2);
    }

    [Fact]
    public async Task A_declaration_with_a_byte_order_mark_is_read()
    {
        // Arrange
        using var f = new AccessPolicyFixture();
        f.Write("observed.json", AppsObservation().ToJsonString());
        await File.WriteAllBytesAsync(Path.Join(f.Directory, "private-bom.yml"), [.. System.Text.Encoding.UTF8.GetPreamble(), .. System.Text.Encoding.UTF8.GetBytes(YamlWriter.Write(AppsDeclaration()))], TestContext.Current.CancellationToken);

        // Act
        var result = await f.Raw("access-policy", "apps", "verify", "--site", Path.Join(f.Directory, "private-bom.yml"));

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(0, result.Output);
    }

    [Theory]
    [InlineData("{\"version\": 2, \"apps\": []}", "Only version 1 of the observation is supported.")]
    [InlineData("{\"version\": 1}", "The observation lacks 'apps'.")]
    [InlineData("{\"version\": 1, \"apps\": [], \"other\": 1}", "The observation has the unknown name 'other'.")]
    [InlineData("{\"version\": 1, \"apps\": [{\"name\": \"a\"}]}", "An observed app lacks 'values'.")]
    [InlineData("{\"version\": 1, \"apps\": [{\"name\": \"a\", \"values\": 1}]}", "An observed app's values must be a mapping.")]
    [InlineData("{\"version\": 1, \"apps\": [{\"name\": \"\", \"values\": {}}]}", "An observed app name must be text.")]
    [InlineData("{\"version\": 1, \"apps\": [{\"name\": \"a\", \"values\": {}}, {\"name\": \"a\", \"values\": {}}]}", "An observed app name must be unique.")]
    [InlineData("{\"version\": 1, \"apps\": [{\"name\": \"a\", \"values\": {}, \"active\": 1}]}", "An observed app's active flag must be true or false.")]
    [InlineData("{\"version\": 1, \"apps\": [], \"standbyStacks\": [1]}", "A name in standbyStacks must be text.")]
    [InlineData("{\"version\": 1, \"apps\": [], \"standbyStacks\": \"x\"}", "standbyStacks must be a list.")]
    [InlineData("[]", "The observation must be a mapping.")]
    [InlineData("{\"version\": \"1\", \"apps\": []}", "Only version 1 of the observation is supported.")]
    [InlineData("{\"version\": 1, \"version\": 1}", "The file is not JSON with unique property names.")]
    [InlineData("not json", "The file is not JSON with unique property names.")]
    public async Task An_observation_that_cannot_be_trusted_is_refused_before_any_verdict(string observation, string message)
    {
        // Arrange
        using var f = new AccessPolicyFixture();

        // Act
        var result = await f.RunText("apps", YamlWriter.Write(AppsDeclaration()), observation);

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(2);
        result.Output.ShouldContain("Invalid app observation: " + message, StringComparison.Ordinal);
        result.Output.ShouldNotContain("OK ", StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_observation_that_is_missing_or_larger_than_one_mebibyte_is_refused_without_a_path()
    {
        // Arrange
        using var f = new AccessPolicyFixture();
        f.Write("private-policy.yml", YamlWriter.Write(AppsDeclaration()));

        // Act
        var missing = await f.Raw("access-policy", "apps", "verify", "--site", Path.Join(f.Directory, "private-policy.yml"));

        // Assert
        missing.ShouldNotLeakSecrets();
        missing.Output.ShouldContain("Invalid app observation: The file does not exist.", StringComparison.Ordinal);
        var large = await f.RunText("apps", YamlWriter.Write(AppsDeclaration()), new string(' ', 1_048_577));
        large.ShouldNotLeakSecrets();
        large.Output.ShouldContain("Invalid app observation: The file is larger than 1 MiB.", StringComparison.Ordinal);
    }

    [UnixFact]
    public async Task An_observation_reached_through_a_symbolic_link_is_not_followed()
    {
        // Arrange
        using var f = new AccessPolicyFixture();
        f.Write("real/observed.json", AppsObservation().ToJsonString());
        Directory.CreateSymbolicLink(Path.Join(f.Directory, "linked"), Path.Join(f.Directory, "real"));
        var declaration = YamlWriter.Write(AppsDeclaration()).Replace("observed: \"observed.json\"", "observed: \"linked/observed.json\"", StringComparison.Ordinal);

        // Act
        var result = await f.RunText("apps", declaration, "{}");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldRejectInput("Invalid app observation: The file cannot be read.");
    }

}
