using System.Net;
using System.Text.Json;
using static SharedKernel.RepoConfig.Tool.Tests.Component.GitHubSettingsSyncTestOperations;

namespace SharedKernel.RepoConfig.Tool.Tests.Component;

/// <summary>Tests the <c>github sync-settings</c> command.</summary>
[Trait(TestTraitNames.CategoryName, TestTraits.CommandLineCategory)]
[Collection(RepoConfigToolEnvironmentGroup.Name)]
public sealed class GitHubSettingsSyncCommandTests
{
    private const string Configuration = """
        { "version": 1, "branchProtection": { "requiredChecks": ["Validate / Result"], "requiredApprovals": 1 } }
        """;

    private const string OpenSettings = """
        { "allow_squash_merge": true, "allow_merge_commit": true, "allow_rebase_merge": true, "delete_branch_on_merge": false }
        """;

    private const string CurrentSettings = """
        {
          "allow_squash_merge": true, "allow_merge_commit": false, "allow_rebase_merge": false, "delete_branch_on_merge": true,
          "squash_merge_commit_title": "PR_TITLE", "squash_merge_commit_message": "PR_BODY"
        }
        """;

    // The pull request rule asks for no approval, code owners review, and the repository has a rule and a bypass actor of its own.
    private const string Ruleset = """
        {
          "id": 7, "name": "default", "target": "branch", "enforcement": "active",
          "bypass_actors": [{ "actor_id": 5, "actor_type": "RepositoryRole", "bypass_mode": "pull_request" }],
          "conditions": { "ref_name": { "exclude": [], "include": ["~DEFAULT_BRANCH"] } },
          "rules": [
            { "type": "required_linear_history" },
            { "type": "deletion" },
            { "type": "non_fast_forward" },
            { "type": "required_signatures" },
            { "type": "pull_request", "parameters": {
              "allowed_merge_methods": ["squash"], "dismiss_stale_reviews_on_push": true, "require_code_owner_review": true,
              "require_last_push_approval": false, "required_approving_review_count": 0, "required_review_thread_resolution": true } },
            { "type": "required_status_checks", "parameters": {
              "do_not_enforce_on_create": true, "strict_required_status_checks_policy": true,
              "required_status_checks": [{ "context": "Validate / Result", "integration_id": 15368 }] } }
          ]
        }
        """;

    [Fact]
    public async Task A_preview_of_a_new_repository_writes_nothing()
    {
        // Arrange
        using var handler = new TestHttpMessageHandler();
        handler.EnqueueJson(HttpStatusCode.OK, OpenSettings);
        handler.EnqueueJson(HttpStatusCode.OK, "[]");

        // Act
        var (exitCode, output, error) = await Run(Configuration, handler);

        // Assert
        exitCode.ShouldBe(0, error);
        output.ShouldBe(
            "preview: would update the merge settings: squash only, with the title and text of the pull request, and delete merged branches.\n"
            + "preview: would create the ruleset default: deletion, non_fast_forward, required_signatures, pull_request, required_status_checks.\n");
        handler.Requests.ShouldAllSatisfy(static request => request.Method.ShouldBe(HttpMethod.Get));
        handler.Requests.Select(static request => request.PathAndQuery)
            .ShouldBe(["/repos/owner/repository", "/repos/owner/repository/rulesets?includes_parents=false&per_page=100"]);
    }

    [Fact]
    public async Task Force_sets_up_a_new_repository()
    {
        // Arrange
        using var handler = new TestHttpMessageHandler();
        handler.EnqueueJson(HttpStatusCode.OK, OpenSettings);
        handler.EnqueueJson(HttpStatusCode.OK, "{}");
        handler.EnqueueJson(HttpStatusCode.OK, "[]");
        handler.EnqueueJson(HttpStatusCode.Created, "{}");

        // Act
        var (exitCode, _, error) = await Run(Configuration, handler, "--force");

        // Assert
        exitCode.ShouldBe(0, error);
        handler.Requests[1].Method.ShouldBe(HttpMethod.Patch);
        using var settings = JsonDocument.Parse(handler.Requests[1].Body.ShouldNotBeNull());
        settings.RootElement.GetProperty("allow_merge_commit").GetBoolean().ShouldBeFalse();
        handler.Requests[3].Method.ShouldBe(HttpMethod.Post);
        using var ruleset = JsonDocument.Parse(handler.Requests[3].Body.ShouldNotBeNull());
        ruleset.RootElement.GetProperty("enforcement").GetString().ShouldBe("active");
        var check = Parameters(ruleset, "required_status_checks").GetProperty("required_status_checks")[0];
        check.GetProperty("context").GetString().ShouldBe("Validate / Result");
        check.GetProperty("integration_id").GetInt32().ShouldBe(15368);
        Parameters(ruleset, "pull_request").GetProperty("required_approving_review_count").GetInt32().ShouldBe(1);
        Parameters(ruleset, "pull_request").GetProperty("require_code_owner_review").GetBoolean().ShouldBeFalse();
    }

    [Fact]
    public async Task An_update_keeps_what_the_configuration_does_not_name()
    {
        // Arrange
        using var handler = new TestHttpMessageHandler();
        handler.EnqueueJson(HttpStatusCode.OK, CurrentSettings);
        handler.EnqueueJson(HttpStatusCode.OK, """[{ "id": 3, "name": "tags" }, { "id": 7, "name": "default" }]""");
        handler.EnqueueJson(HttpStatusCode.OK, Ruleset);
        handler.EnqueueJson(HttpStatusCode.OK, "{}");

        // Act
        var (exitCode, output, error) = await Run(Configuration, handler, "--force");

        // Assert
        exitCode.ShouldBe(0, error);
        output.ShouldBe("owner/repository: the merge settings are current.\nUpdated the ruleset default: pull_request.\n");
        handler.Requests[3].Method.ShouldBe(HttpMethod.Put);
        handler.Requests[3].PathAndQuery.ShouldBe("/repos/owner/repository/rulesets/7");
        using var ruleset = JsonDocument.Parse(handler.Requests[3].Body.ShouldNotBeNull());
        ruleset.RootElement.GetProperty("bypass_actors")[0].GetProperty("actor_id").GetInt32().ShouldBe(5);
        ruleset.RootElement.GetProperty("rules").EnumerateArray().Select(static rule => rule.GetProperty("type").GetString())
            .ShouldContain("required_linear_history");
        Parameters(ruleset, "pull_request").GetProperty("require_code_owner_review").GetBoolean().ShouldBeTrue();
        Parameters(ruleset, "pull_request").GetProperty("required_approving_review_count").GetInt32().ShouldBe(1);
    }

    [Theory]
    [InlineData("\"active\"", "\"active\"", "owner/repository: the ruleset default is current.\n")]
    [InlineData("\"active\"", "\"disabled\"", "Updated the ruleset default: enforcement.\n")]
    public async Task Only_a_ruleset_that_differs_is_written(string valid, string changed, string expected)
    {
        // Arrange
        using var handler = new TestHttpMessageHandler();
        handler.EnqueueJson(HttpStatusCode.OK, CurrentSettings);
        handler.EnqueueJson(HttpStatusCode.OK, """[{ "id": 7, "name": "default" }]""");
        handler.EnqueueJson(HttpStatusCode.OK, Ruleset.Replace(valid, changed, StringComparison.Ordinal));
        handler.EnqueueJson(HttpStatusCode.OK, "{}");

        // Act
        var (exitCode, output, error) = await Run(Configuration.Replace("\"requiredApprovals\": 1", "\"requiredApprovals\": 0", StringComparison.Ordinal), handler, "--force");

        // Assert
        exitCode.ShouldBe(0, error);
        output.ShouldEndWith(expected, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("{ \"version\": 1 }", "has no branchProtection section")]
    [InlineData("{ \"version\": 1, \"branchProtection\": { \"requiredChecks\": [] } }", "must name at least one check")]
    [InlineData("{ \"version\": 1, \"branchProtection\": { \"requiredChecks\": [\" a\"] } }", "without control characters or surrounding white space")]
    [InlineData("{ \"version\": 1, \"branchProtection\": { \"requiredChecks\": [\"a\", \"a\"] } }", "repeats a check")]
    [InlineData("{ \"version\": 1, \"branchProtection\": { \"requiredChecks\": [\"a\"], \"requiredApprovals\": 11 } }", "must be from 0 to 10")]
    public async Task An_unusable_section_sends_no_request(string configuration, string expected)
    {
        // Arrange
        using var handler = new TestHttpMessageHandler();

        // Act
        var (exitCode, _, error) = await Run(configuration, handler, "--force");

        // Assert
        exitCode.ShouldBe(1);
        error.ShouldContain(expected, StringComparison.Ordinal);
        handler.Requests.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("\"include\": [\"~DEFAULT_BRANCH\"]", "\"include\": [\"~DEFAULT_BRANCH\", \"refs/heads/release/*\"]")]
    [InlineData("\"exclude\": []", "\"exclude\": [\"refs/heads/main\"]")]
    [InlineData("\"target\": \"branch\"", "\"target\": \"tag\"")]
    public async Task A_ruleset_that_covers_something_else_is_not_overwritten(string valid, string changed)
    {
        // Arrange
        using var handler = new TestHttpMessageHandler();
        handler.EnqueueJson(HttpStatusCode.OK, CurrentSettings);
        handler.EnqueueJson(HttpStatusCode.OK, """[{ "id": 7, "name": "default" }]""");
        handler.EnqueueJson(HttpStatusCode.OK, Ruleset.Replace(valid, changed, StringComparison.Ordinal));

        // Act
        var (exitCode, _, error) = await Run(Configuration, handler, "--force");

        // Assert
        exitCode.ShouldBe(1);
        error.ShouldContain("covers something else than the default branch", StringComparison.Ordinal);
        handler.Requests.ShouldAllSatisfy(static request => request.Method.ShouldBe(HttpMethod.Get));
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("{}")]
    [InlineData("[{ \"name\": \"default\" }]")]
    public async Task An_invalid_list_of_rulesets_writes_nothing(string rulesets)
    {
        // Arrange
        using var handler = new TestHttpMessageHandler();
        handler.EnqueueJson(HttpStatusCode.OK, CurrentSettings);
        handler.EnqueueJson(HttpStatusCode.OK, rulesets);

        // Act
        var (exitCode, _, error) = await Run(Configuration, handler, "--force");

        // Assert
        exitCode.ShouldBe(1);
        error.ShouldContain("GitHub settings sync returned an invalid response.", StringComparison.Ordinal);
        handler.Requests.Count.ShouldBe(2);
    }
}
