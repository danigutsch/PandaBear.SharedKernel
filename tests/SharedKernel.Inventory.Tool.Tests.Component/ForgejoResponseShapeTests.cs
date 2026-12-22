using System.Text.Json.Nodes;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Proves how the tool reads the variations of live Forgejo answers that it tolerates, and which it refuses.</summary>
public sealed class ForgejoResponseShapeTests
{
    [Fact]
    public async Task A_rule_that_names_only_its_rule_name_is_matched_by_it()
    {
        // Arrange
        using var f = new ForgejoFixture();
        f.Forge.AddRule("acme/widgets", "main");
        f.Forge.Rules("acme/widgets")[0].Remove("branch_name");

        // Act
        var result = await f.Run("protection", "verify");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(0, result.Output);
    }

    [Fact]
    public async Task A_rule_without_any_name_is_undeclared_and_the_declared_rule_is_still_created()
    {
        // Arrange
        using var f = new ForgejoFixture();
        f.Forge.AddRule("acme/widgets", "x");
        f.Forge.Rules("acme/widgets")[0].Remove("branch_name");
        f.Forge.Rules("acme/widgets")[0].Remove("rule_name");

        // Act
        var result = await f.Run("protection", "plan");

        // Assert
        result.ShouldNotLeakSecrets();
        result.Output.ShouldContain("rule '' for branch '' is not declared", StringComparison.Ordinal);
        result.Output.ShouldContain("would create", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("null", "live []")]
    [InlineData("[null]", "live [\"\"]")]
    [InlineData("[\"zz\",\"ci / build (pull_request)\"]", "live [\"ci / build (pull_request)\",\"zz\"]")]
    public async Task Live_contexts_are_compared_as_sorted_sets_and_missing_ones_as_empty(string live, string expected)
    {
        // Arrange
        using var f = new ForgejoFixture();
        f.Forge.AddRule("acme/widgets", "main");
        f.Forge.Rules("acme/widgets")[0]["status_check_contexts"] = JsonNode.Parse(live);

        // Act
        var result = await f.Run("protection", "plan");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(0, result.Output);
        result.Output.ShouldContain(expected, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("""[{"head":{}}]""")]
    [InlineData("""[{"head":{"sha":""}}]""")]
    [InlineData("""[{"head":{"sha":"not-hex"}}]""")]
    [InlineData("""[{"title":"no head"}]""")]
    public async Task A_pull_request_without_a_usable_head_reports_nothing(string pulls)
    {
        // Arrange
        using var f = new ForgejoFixture();
        f.Forge.Replace("/pulls", pulls);

        // Act
        var result = await f.Run("protection", "apply");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(2);
        result.Output.ShouldContain("seen instead: []", StringComparison.Ordinal);
        f.Forge.Writes.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_status_without_a_context_is_ignored_and_one_with_it_confirms_the_declaration()
    {
        // Arrange
        using var f = new ForgejoFixture();
        f.Forge.Replace("/statuses", """[{"status":"success"},{"context":"ci / build (pull_request)"}]""");

        // Act, Assert
        var applyRun = await f.Run("protection", "apply");
        applyRun.ShouldNotLeakSecrets();
        applyRun.ExitCode.ShouldBe(0);
    }

    [Fact]
    public async Task A_repository_that_omits_the_deletion_setting_reads_as_false_and_a_true_one_drifts_from_a_false_declaration()
    {
        // Arrange
        using var f = new ForgejoFixture();
        f.Forge.AddRule("acme/widgets", "main");
        f.Forge.Replace("orgs/acme/repos", """[{"full_name":"acme/widgets","default_branch":"main"},{"full_name":"acme/scratch","default_branch":"main"}]""");

        // Act
        var first = await f.Run("protection", "verify");

        // Assert
        first.ShouldNotLeakSecrets();
        first.ExitCode.ShouldBe(0, first.Output);
        f.Forge.Replace("orgs/acme/repos", """[{"full_name":"acme/widgets","default_branch":"main","default_delete_branch_after_merge":true},{"full_name":"acme/scratch","default_branch":"main"}]""");
        var result = await f.Run("protection", "verify");
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(1);
        result.Output.ShouldContain("delete_branch_after_merge expected false, live true", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_default_branch_of_the_wrong_type_reads_as_no_default_branch()
    {
        // Arrange
        using var f = new ForgejoFixture();
        f.Forge.Replace("orgs/acme/repos", """[{"full_name":"acme/widgets","default_branch":5},{"full_name":"acme/scratch","default_branch":null}]""");

        // Act
        var result = await f.Run("protection", "apply");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(2);
        result.Output.ShouldContain("the API reports no default branch", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("admin/orgs", """[{"name":"acme"}]""")]
    [InlineData("orgs/acme/repos", """[{"default_branch":"main"}]""")]
    [InlineData("orgs/acme/repos", """[{"full_name":"acme/widgets","default_branch":"main","default_delete_branch_after_merge":"yes"}]""")]
    public async Task A_listing_member_of_the_wrong_type_stops_protection(string fragment, string json)
    {
        // Arrange
        using var f = new ForgejoFixture();
        f.Forge.Replace(fragment, json);

        // Act, Assert
        var planRun = await f.Run("protection", "plan");
        planRun.ShouldNotLeakSecrets();
        planRun.ExitCode.ShouldBe(2);
    }

    [Theory]
    [InlineData("""[{"name":"Owners"}]""")]
    [InlineData("""[{"name":"Owners","id":"7"}]""")]
    [InlineData("""[{"name":"Owners","id":-3}]""")]
    [InlineData("""[{"name":null,"id":7}]""")]
    [InlineData("""[]""")]
    public async Task A_team_listing_without_a_usable_match_stops_access(string teams)
    {
        // Arrange
        using var f = new ForgejoFixture();
        f.Forge.Replace("acme/teams", teams);

        // Act, Assert
        var applyRun = await f.Run("access", "apply");
        applyRun.ShouldNotLeakSecrets();
        applyRun.ExitCode.ShouldBe(2);
        f.Forge.Writes.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("admin/users", """[{"login":""}]""")]
    [InlineData("admin/users", """[{"login":5}]""")]
    [InlineData("members", """[{"login":""}]""")]
    public async Task A_person_without_a_usable_login_stops_access(string fragment, string json)
    {
        // Arrange
        using var f = new ForgejoFixture();
        f.Forge.Replace(fragment, json);

        // Act, Assert
        var planRun = await f.Run("access", "plan");
        planRun.ShouldNotLeakSecrets();
        planRun.ExitCode.ShouldBe(2);
    }

    [Fact]
    public async Task The_default_environment_and_transport_report_a_missing_token_and_an_unreachable_server()
    {
        // Arrange
        using var root = new TemporaryDirectory();
        var path = Path.Join(root.Path, "forge.yml");
        const string Variable = "SHAREDKERNEL_FORGEJO_TEST_TOKEN_REF";

        // Act
        await File.WriteAllTextAsync(path, ForgejoFixture.Declaration.Replace("FORGE_TOKEN_REF", Variable, StringComparison.Ordinal)
            .Replace("https://forge.test", "http://127.0.0.1:1", StringComparison.Ordinal), TestContext.Current.CancellationToken);
        var planRun = await InventoryCommandHarness.Invoke("forgejo", "access", "plan", "--site", path);

        // Assert
        planRun.Error.ShouldContain("token named by the declaration is missing", StringComparison.Ordinal);
        using var scoped = new ScopedEnvironmentVariable(Variable, "synthetic-token-value");
        var result = await InventoryCommandHarness.Invoke("forgejo", "access", "plan", "--site", path);
        result.ExitCode.ShouldBe(2);
        result.Error.ShouldContain("did not confirm the declared state.", StringComparison.Ordinal);
        result.Error.ShouldNotContain("synthetic-token-value", StringComparison.Ordinal);
    }
}
