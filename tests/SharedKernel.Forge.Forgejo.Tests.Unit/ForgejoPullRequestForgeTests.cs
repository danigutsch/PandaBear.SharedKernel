using System.Net;

namespace SharedKernel.Forge.Forgejo.Tests.Unit;

/// <summary>Guards the requests that the Forgejo adapter sends and how it reads the answers.</summary>
[Trait(TestTraitNames.CapabilityName, "Forge")]
public sealed class ForgejoPullRequestForgeTests
{
    [Fact]
    public async Task Open_pull_requests_are_read_past_the_first_page()
    {
        // Arrange
        using var scenario = new ForgejoScenario();
        scenario.EnqueuePage("[" + string.Join(',', Enumerable.Range(1, 50).Select(static number => ForgejoScenario.PullRequest(number))) + "]", total: 51);
        scenario.EnqueuePage("[" + ForgejoScenario.PullRequest(51) + "]", total: 51);

        // Act
        var open = await scenario.Forge.ListOpen(TestContext.Current.CancellationToken);

        // Assert
        open.ShouldHaveCount(51, "a pull request beyond the first page would never be landed");
        scenario.Handler.Requests.Select(static request => request.PathAndQuery).ShouldBe(
        [
            "/api/v1/repos/owner/name/pulls?state=open&sort=oldest&limit=50&page=1",
            "/api/v1/repos/owner/name/pulls?state=open&sort=oldest&limit=50&page=2",
        ]);
    }

    [Theory]
    [InlineData("1", false)]
    [InlineData("2", true)]
    [InlineData("null", true)]
    public async Task A_head_counts_as_this_repository_only_when_the_forge_says_so(string headRepository, bool fromFork)
    {
        // Arrange
        using var scenario = new ForgejoScenario();
        scenario.EnqueuePage("[" + ForgejoScenario.PullRequest(7, "feat/a", headRepository) + "]", total: 1);

        // Act
        var open = await scenario.Forge.ListOpen(TestContext.Current.CancellationToken);

        // Assert
        open.ShouldHaveSingleItem().ShouldBe(
            new OpenPullRequest(7, "feat: change", string.Empty, "feat/a", "abc7", "main", true, fromFork, false, null),
            "a head whose repository is gone or unknown must not be taken for a branch of this repository");
    }

    [Fact]
    public async Task A_merge_names_the_judged_head_the_style_and_the_branch_deletion()
    {
        // Arrange
        using var scenario = new ForgejoScenario();
        scenario.Handler.EnqueueJson(HttpStatusCode.OK, "{}");

        // Act
        await scenario.Forge.Merge(12, new MergeRequest("abc", MergeStyle.FastForwardOnly, DeleteBranch: true), TestContext.Current.CancellationToken);

        // Assert
        var request = scenario.Handler.Requests.ShouldHaveSingleItem();
        request.PathAndQuery.ShouldBe("/api/v1/repos/owner/name/pulls/12/merge");
        request.Body.ShouldBe("""{"Do":"fast-forward-only","head_commit_id":"abc","delete_branch_after_merge":true}""", userMessage: "without the head the forge would merge commits that were pushed after the checks were read");
    }

    [Fact]
    public async Task A_refused_merge_reports_its_status_and_never_the_answer_of_the_forge()
    {
        // Arrange
        using var scenario = new ForgejoScenario();
        scenario.Handler.EnqueueJson(HttpStatusCode.Conflict, """{"message":"head out of date secret-detail"}""");

        // Act
        var exception = await ShouldAssertionExtensions.ShouldThrow<ForgeException>(
            async () => await scenario.Forge.Merge(12, new MergeRequest("abc", MergeStyle.Merge, DeleteBranch: true), TestContext.Current.CancellationToken));

        // Assert
        exception.Status.ShouldBe(409);
        exception.IsTransient.ShouldBeFalse("a refusal is an answer, so the pull request is parked and the merge is not sent again");
        exception.Message.ShouldNotContain("secret-detail", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_branch_brings_the_checks_that_its_protection_requires()
    {
        // Arrange
        using var scenario = new ForgejoScenario();
        scenario.Handler.EnqueueJson(HttpStatusCode.OK, """{ "name": "main", "commit": { "id": "def" }, "enable_status_check": true, "status_check_contexts": ["check / *"] }""");
        scenario.Handler.EnqueueJson(HttpStatusCode.OK, """{ "name": "feat/a", "commit": { "id": "abc" }, "enable_status_check": false, "status_check_contexts": ["stale"] }""");
        scenario.Handler.EnqueueJson(HttpStatusCode.NotFound, """{"message":"not found"}""");

        // Act
        var trunk = await scenario.Forge.FindBranch("main", TestContext.Current.CancellationToken);
        var branch = await scenario.Forge.FindBranch("feat/a b", TestContext.Current.CancellationToken);
        var gone = await scenario.Forge.FindBranch("gone", TestContext.Current.CancellationToken);

        // Assert
        trunk.ShouldNotBeNull().RequiredContexts.ShouldBe(["check / *"]);
        branch.ShouldNotBeNull().RequiredContexts.ShouldBeEmpty("contexts of a status check that is turned off are not required");
        gone.ShouldBeNull();
        scenario.Handler.Requests[1].PathAndQuery.ShouldBe("/api/v1/repos/owner/name/branches/feat/a%20b");
    }

    [Fact]
    public async Task An_answer_that_is_not_the_expected_document_is_an_error_of_the_forge()
    {
        // Arrange
        using var scenario = new ForgejoScenario();
        scenario.Handler.EnqueueJson(HttpStatusCode.OK, """{ "state": "open" }""");

        // Act
        var exception = await ShouldAssertionExtensions.ShouldThrow<ForgeException>(
            async () => await scenario.Forge.Read(3, TestContext.Current.CancellationToken));

        // Assert
        exception.Message.ShouldBe("Forgejo merge train returned an invalid response.");
    }

    [Fact]
    public async Task Closing_commenting_and_deleting_address_the_pull_request_and_the_branch()
    {
        // Arrange
        using var scenario = new ForgejoScenario();
        scenario.Handler.EnqueueJson(HttpStatusCode.Created, "{}");
        scenario.Handler.EnqueueJson(HttpStatusCode.Created, "{}");
        scenario.Handler.Enqueue(new HttpResponseMessage(HttpStatusCode.NoContent));

        // Act
        await scenario.Forge.Comment(4, "landed", TestContext.Current.CancellationToken);
        await scenario.Forge.Close(4, TestContext.Current.CancellationToken);
        await scenario.Forge.DeleteBranch("feat/a", TestContext.Current.CancellationToken);

        // Assert
        scenario.Handler.Requests.Select(static request => $"{request.Method} {request.PathAndQuery} {request.Body}").ShouldBe(
        [
            """POST /api/v1/repos/owner/name/issues/4/comments {"body":"landed"}""",
            """PATCH /api/v1/repos/owner/name/pulls/4 {"state":"closed"}""",
            "DELETE /api/v1/repos/owner/name/branches/feat/a ",
        ]);
    }

    [Theory]
    [InlineData("author/change", "change")]
    [InlineData("author/ci/change", "ci/change")]
    [InlineData("other/change", null)]
    [InlineData("change", null)]
    public async Task The_topic_of_a_pull_request_without_a_branch_is_the_label_of_its_head_without_the_author(string label, string? topic)
    {
        // Arrange
        using var scenario = new ForgejoScenario();
        scenario.EnqueuePage($$"""[{ "number": 3, "title": "WIP: change", "body": "", "draft": true, "mergeable": true, "user": { "login": "author" }, "head": { "ref": "refs/pull/3/head", "label": "{{label}}", "sha": "abc", "repo_id": 1 }, "base": { "ref": "main", "sha": "def", "repo_id": 1 } }]""", total: 1);

        // Act
        var open = await scenario.Forge.ListOpen(TestContext.Current.CancellationToken);

        // Assert
        var pull = open.ShouldHaveSingleItem();
        pull.Topic.ShouldBe(topic, "a topic that is guessed opens a second pull request on the next push");
        pull.Draft.ShouldBeTrue();
    }

    [Fact]
    public async Task The_checks_of_a_commit_are_read_per_context()
    {
        // Arrange
        using var scenario = new ForgejoScenario();
        scenario.EnqueuePage("""{ "state": "pending", "statuses": [{ "context": "check / build", "status": "success", "target_url": "/owner/name/actions/runs/4/jobs/0" }, { "context": "check / test", "status": "pending" }] }""", total: 2);

        // Act
        var checks = await scenario.Forge.ReadChecks("abc", TestContext.Current.CancellationToken);

        // Assert
        checks.ShouldBe([new CommitCheck("check / build", "success", "/owner/name/actions/runs/4/jobs/0"), new CommitCheck("check / test", "pending", null)]);
        scenario.Handler.Requests.ShouldHaveSingleItem().PathAndQuery.ShouldBe("/api/v1/repos/owner/name/commits/abc/status?limit=50&page=1");
    }

    [Fact]
    public async Task How_far_a_head_is_behind_is_the_number_of_commits_from_the_head_to_the_base()
    {
        // Arrange
        using var scenario = new ForgejoScenario();
        scenario.Handler.EnqueueJson(HttpStatusCode.OK, """{ "total_commits": 3, "commits": [] }""");

        // Act
        var behind = await scenario.Forge.CountBehind("abc", "def", TestContext.Current.CancellationToken);

        // Assert
        behind.ShouldBe(3);
        scenario.Handler.Requests.ShouldHaveSingleItem().PathAndQuery.ShouldBe("/api/v1/repos/owner/name/compare/abc...def");
    }

    [Fact]
    public async Task The_action_tasks_are_read_to_the_count_that_their_envelope_names()
    {
        // Arrange
        using var scenario = new ForgejoScenario();
        scenario.Handler.EnqueueJson(HttpStatusCode.OK, """{ "total_count": 1, "workflow_runs": [{ "run_number": 4, "head_sha": "abc", "status": "success" }] }""");

        // Act
        var tasks = await scenario.Forge.ListTasks(TestContext.Current.CancellationToken);

        // Assert
        tasks.ShouldBe([new ActionTask(4, "abc", "success")]);
        scenario.Handler.Requests.ShouldHaveSingleItem().PathAndQuery.ShouldBe("/api/v1/repos/owner/name/actions/tasks?limit=50&page=1");
    }

    [Fact]
    public async Task An_opened_pull_request_answers_with_its_number()
    {
        // Arrange
        using var scenario = new ForgejoScenario();
        scenario.Handler.EnqueueJson(HttpStatusCode.Created, """{ "number": 31 }""");

        // Act
        var number = await scenario.Forge.Open(new NewPullRequest("feat: change", "Closes nothing.", "feat/a", "main"), TestContext.Current.CancellationToken);

        // Assert
        number.ShouldBe(31);
        var request = scenario.Handler.Requests.ShouldHaveSingleItem();
        request.PathAndQuery.ShouldBe("/api/v1/repos/owner/name/pulls");
        request.Body.ShouldBe("""{"title":"feat: change","body":"Closes nothing.","head":"feat/a","base":"main"}""");
    }

    [Fact]
    public async Task A_pull_request_is_read_back_with_its_state_and_its_head()
    {
        // Arrange
        using var scenario = new ForgejoScenario();
        scenario.Handler.EnqueueJson(HttpStatusCode.OK, """{ "state": "closed", "merged": true, "head": { "sha": "abc" } }""");

        // Act
        var outcome = await scenario.Forge.Read(12, TestContext.Current.CancellationToken);

        // Assert
        outcome.ShouldBe(new PullRequestOutcome(false, true, "abc"));
    }
}
