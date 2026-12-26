using System.Net;

namespace SharedKernel.RepoConfig.Tool.Tests.Component;

/// <summary>Tests <c>verify-closing-issue</c>, which requires a pull request to name an open issue that it closes.</summary>
[Trait(TestTraitNames.CategoryName, TestTraits.CommandLineCategory)]
[Collection(RepoConfigToolEnvironmentGroup.Name)]
public sealed class VerifyClosingIssueCommandTests
{
    private const string Own = ClosingIssueScenario.Repository;

    [Fact]
    public async Task A_closing_reference_in_the_title_to_an_open_issue_passes()
    {
        // Arrange
        using var pullRequest = ClosingIssueScenario.OpenPullRequest();
        pullRequest.Title("Fixes #3");
        pullRequest.OpenIssue(3);

        // Act
        var run = await pullRequest.Verify();

        // Assert
        run.ShouldSucceedQuietly();
        run.Output.ShouldBe($"{Own}#3: open issue\nPull request 2 closes {Own}#3.\n");
        pullRequest.Requests.ShouldBe([ClosingIssueScenario.PullRequestRead, $"{Own}/issue-3/token"]);
    }

    [Fact]
    public async Task One_open_issue_is_enough_beside_a_closed_and_a_missing_one()
    {
        // Arrange
        using var pullRequest = ClosingIssueScenario.OpenPullRequest();
        pullRequest.Body("Resolves: #3 and fixes #7 and closes #404");
        pullRequest.OpenIssue(3);
        pullRequest.ClosedIssue(7);

        // Act
        var run = await pullRequest.Verify();

        // Assert
        run.ShouldSucceedQuietly();
        run.Output.ShouldBe($"{Own}#3: open issue\n{Own}#7: closed issue\n{Own}#404: not readable\nPull request 2 closes {Own}#3.\n");
        pullRequest.Requests.ShouldBe([ClosingIssueScenario.PullRequestRead, $"{Own}/issue-3/token", $"{Own}/issue-7/token", $"{Own}/issue-404/token"]);
    }

    [Fact]
    public async Task A_reference_in_the_branch_name_to_another_repository_is_read_without_the_token()
    {
        // Arrange
        using var pullRequest = ClosingIssueScenario.OpenPullRequest();
        pullRequest.Branch("resolved other/public#3");
        pullRequest.OpenIssueOf("other/public", 3);

        // Act
        var run = await pullRequest.Verify();

        // Assert
        run.ShouldSucceedQuietly();
        pullRequest.Requests.ShouldBe([ClosingIssueScenario.PullRequestRead, "other/public/issue-3/anonymous"]);
    }

    [Fact]
    public async Task A_qualified_and_a_short_reference_to_the_same_issue_are_read_once()
    {
        // Arrange
        using var pullRequest = ClosingIssueScenario.OpenPullRequest();
        pullRequest.Body($"Closed {Own}#3 and resolves #3");
        pullRequest.OpenIssue(3);

        // Act
        var run = await pullRequest.Verify();

        // Assert
        run.ShouldSucceedQuietly();
        pullRequest.Requests.ShouldBe([ClosingIssueScenario.PullRequestRead, $"{Own}/issue-3/token"]);
    }

    [Fact]
    public async Task An_issue_of_a_repository_that_cannot_be_read_anonymously_does_not_count()
    {
        // Arrange
        using var pullRequest = ClosingIssueScenario.OpenPullRequest();
        pullRequest.Body("Fixes other/private#3");

        // Act
        var run = await pullRequest.Verify();

        // Assert
        run.ShouldFail(1, "No closing reference names an open issue: other/private#3 cannot be read.");
        pullRequest.Requests.ShouldBe([ClosingIssueScenario.PullRequestRead, "other/private/issue-3/anonymous"]);
    }

    [Fact]
    public async Task A_repository_name_in_another_case_does_not_get_the_token()
    {
        // Arrange
        using var pullRequest = ClosingIssueScenario.OpenPullRequest();
        pullRequest.Body("Fixes Fixture/machines#3");
        pullRequest.OpenIssueOf("Fixture/machines", 3);

        // Act
        var run = await pullRequest.Verify();

        // Assert
        run.ShouldSucceedQuietly();
        pullRequest.Requests.ShouldBe([ClosingIssueScenario.PullRequestRead, "Fixture/machines/issue-3/anonymous"]);
    }

    [Theory]
    [InlineData("`Fixes #3`\n\n```text\nresolves #3\n```\n> closes #3\n<!-- closes #3 -->")]
    [InlineData("Here is `a full span\nCloses #3`.")]
    [InlineData("~~~\nCloses #3")]
    [InlineData("`fixes#3`")]
    [InlineData("")]
    public async Task A_description_that_only_quotes_or_mentions_an_issue_has_no_closing_reference(string body)
    {
        // Arrange
        using var pullRequest = ClosingIssueScenario.OpenPullRequest();
        pullRequest.Title("References #3");
        pullRequest.Body(body);
        pullRequest.OpenIssue(3);

        // Act
        var run = await pullRequest.Verify();

        // Assert
        run.ShouldFail(2, "Name an open issue with a closing reference such as Closes #12.");
        pullRequest.Requests.ShouldBe([ClosingIssueScenario.PullRequestRead], "No issue is read without a closing reference.");
    }

    [Theory]
    [InlineData("Closes#3", "", "topic", "Closes#3")]
    [InlineData("Title", "Closes #3 and fixed:#7, RESOLVES:other/public#9 and fixed:#7", "topic", "fixed:#7, RESOLVES:other/public#9")]
    [InlineData("Title", "", "fix#3", "fix#3")]
    public async Task A_closing_verb_without_white_space_before_the_reference_fails_even_where_no_reference_is_required(
        string title, string body, string branch, string expectedUnspaced)
    {
        // Arrange
        using var pullRequest = ClosingIssueScenario.OpenPullRequest();
        pullRequest.Title(title);
        pullRequest.Body(body);
        pullRequest.Branch(branch);
        pullRequest.OpenIssue(3);

        // Act
        var run = await pullRequest.Verify("--allow-no-reference");

        // Assert
        run.ShouldFail(2, $"A closing verb stands directly before its reference, which the forge does not read as closing: {expectedUnspaced}. Write it with a space, such as Closes #12.");
        pullRequest.Requests.ShouldBe([ClosingIssueScenario.PullRequestRead], "No issue is read for a reference that closes nothing.");
    }

    [Theory]
    [InlineData("prefix#3 and `closes#3`")]
    [InlineData("~~~\ncloses#3\n~~~\n> fix#3")]
    public async Task A_word_that_ends_in_a_closing_verb_and_a_quoted_form_are_not_unspaced_references(string body)
    {
        // Arrange
        using var pullRequest = ClosingIssueScenario.OpenPullRequest();
        pullRequest.Title("Closes #3");
        pullRequest.Body(body);
        pullRequest.OpenIssue(3);

        // Act
        var run = await pullRequest.Verify();

        // Assert
        run.ShouldSucceedQuietly();
    }

    [Fact]
    public async Task A_backtick_without_a_partner_is_ordinary_text()
    {
        // Arrange
        using var pullRequest = ClosingIssueScenario.OpenPullRequest();
        pullRequest.Body("An unmatched ` in ordinary prose.\n\nCloses #3");
        pullRequest.OpenIssue(3);

        // Act
        var run = await pullRequest.Verify();

        // Assert
        run.ShouldSucceedQuietly();
        pullRequest.Requests.ShouldBe([ClosingIssueScenario.PullRequestRead, $"{Own}/issue-3/token"]);
    }

    [Fact]
    public async Task A_reference_to_a_repository_name_that_is_a_relative_path_cannot_be_verified()
    {
        // Arrange
        using var pullRequest = ClosingIssueScenario.OpenPullRequest();
        pullRequest.Body("Fixes ../private#3");

        // Act
        var run = await pullRequest.Verify();

        // Assert
        run.ShouldFail(2, "A reference names an invalid repository or issue number.");
        pullRequest.Requests.ShouldBe([ClosingIssueScenario.PullRequestRead]);
    }

    [Fact]
    public async Task A_closing_reference_to_a_pull_request_does_not_count()
    {
        // Arrange
        using var pullRequest = ClosingIssueScenario.OpenPullRequest();
        pullRequest.Body("Closes #8");
        pullRequest.OtherPullRequest(8);

        // Act
        var run = await pullRequest.Verify();

        // Assert
        run.ShouldFail(1, $"No closing reference names an open issue: {Own}#8 is a pull request.");
        run.Output.ShouldBe($"{Own}#8: pull request\n");
    }

    [Fact]
    public async Task A_closing_reference_to_a_closed_issue_does_not_count()
    {
        // Arrange
        using var pullRequest = ClosingIssueScenario.OpenPullRequest();
        pullRequest.Body("Closes #7");
        pullRequest.ClosedIssue(7);

        // Act
        var run = await pullRequest.Verify();

        // Assert
        run.ShouldFail(1, $"No closing reference names an open issue: {Own}#7 is closed.");
        pullRequest.Requests.ShouldBe([ClosingIssueScenario.PullRequestRead, $"{Own}/issue-7/token"]);
    }

    [Theory]
    [InlineData(HttpStatusCode.Found, """{"number":9,"state":"open","pull_request":null}""", "Forgejo closing issue check failed with HTTP 302 for fixture/machines#9.")]
    [InlineData(HttpStatusCode.OK, """{"number":3,"state":"open","pull_request":null}""", "Forgejo closing issue check returned an invalid response.")]
    [InlineData(HttpStatusCode.OK, "{", "Forgejo closing issue check returned an invalid response.")]
    [InlineData(HttpStatusCode.OK, """{"number":9,"state":"merged","pull_request":null}""", "Forgejo closing issue check returned an invalid response.")]
    [InlineData(HttpStatusCode.OK, """{"number":9,"state":"open"}""", "Forgejo closing issue check returned an invalid response.")]
    [InlineData(HttpStatusCode.InternalServerError, "{}", "Forgejo closing issue check failed with HTTP 500 for fixture/machines#9.")]
    public async Task An_answer_for_an_issue_that_cannot_be_trusted_stops_the_check(HttpStatusCode status, string json, string expectedError)
    {
        // Arrange
        using var pullRequest = ClosingIssueScenario.OpenPullRequest();
        pullRequest.Body("Closes #9 and closes #3");
        pullRequest.OpenIssue(3);
        pullRequest.IssueAnswer(9, status, json);

        // Act
        var run = await pullRequest.Verify();

        // Assert
        run.ShouldFail(2, expectedError);
        pullRequest.Requests.ShouldBe([ClosingIssueScenario.PullRequestRead, $"{Own}/issue-9/token"], "An open issue after the answer must not turn the check green.");
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized)]
    [InlineData(HttpStatusCode.Forbidden)]
    [InlineData(HttpStatusCode.Gone)]
    public async Task An_issue_that_the_forge_refuses_to_show_does_not_count(HttpStatusCode status)
    {
        // Arrange
        using var pullRequest = ClosingIssueScenario.OpenPullRequest();
        pullRequest.Body("Closes #9");
        pullRequest.IssueAnswer(9, status, "{}");

        // Act
        var run = await pullRequest.Verify();

        // Assert
        run.ShouldFail(1, $"No closing reference names an open issue: {Own}#9 cannot be read.");
    }

    [Fact]
    public async Task Another_head_commit_than_the_pull_request_has_stops_the_check_before_any_issue_is_read()
    {
        // Arrange
        using var pullRequest = ClosingIssueScenario.OpenPullRequest();
        pullRequest.Body("Fixes #3");
        pullRequest.OpenIssue(3);

        // Act
        var run = await pullRequest.VerifyHead(new string('b', 40));

        // Assert
        run.ShouldFail(2, "Pull request 2 is closed or its head commit is not the given one.");
        pullRequest.Requests.ShouldBe([ClosingIssueScenario.PullRequestRead]);
    }

    [Fact]
    public async Task A_closed_pull_request_stops_the_check_before_any_issue_is_read()
    {
        // Arrange
        using var pullRequest = ClosingIssueScenario.OpenPullRequest();
        pullRequest.Body("Fixes #3");
        pullRequest.OpenIssue(3);
        pullRequest.Close();

        // Act
        var run = await pullRequest.Verify();

        // Assert
        run.ShouldFail(2, "Pull request 2 is closed or its head commit is not the given one.");
        pullRequest.Requests.ShouldBe([ClosingIssueScenario.PullRequestRead]);
    }

    [Theory]
    [InlineData("unknown")]
    [InlineData("0123456789abcdef")]
    [InlineData("0123456789abcdef0123456789abcdef0123456g")]
    public async Task A_head_that_is_not_a_full_commit_ID_sends_no_request(string head)
    {
        // Arrange
        using var pullRequest = ClosingIssueScenario.OpenPullRequest();
        pullRequest.Body("Fixes #3");

        // Act
        var run = await pullRequest.VerifyHead(head);

        // Assert
        run.ShouldFail(2, "The head must be the full commit ID of the pull request head: 40 hexadecimal digits.");
        pullRequest.Requests.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("0")]
    [InlineData("-2")]
    [InlineData("two")]
    [InlineData("")]
    public async Task A_pull_request_number_that_is_not_positive_sends_no_request(string number)
    {
        // Arrange
        using var pullRequest = ClosingIssueScenario.OpenPullRequest();

        // Act
        var run = await pullRequest.Run(
            ["verify-closing-issue", "--forgejo", "https://forge.example", "--repository", Own, "--pull-request", number, "--head", ClosingIssueScenario.HeadCommit]);

        // Assert
        run.ShouldFail(2, "The pull request number must be a positive whole number.");
        pullRequest.Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_transport_failure_stops_the_check_without_repeating_its_message()
    {
        // Arrange
        using var pullRequest = ClosingIssueScenario.OpenPullRequest();
        pullRequest.Body("Closes #3");
        var failure = new HttpRequestException("The remote certificate is invalid for " + ClosingIssueForge.Token);
        pullRequest.Forge.TransportFailure = failure;

        // Act
        var run = await pullRequest.Verify();

        // Assert
        run.ShouldFail(2, "Forgejo closing issue check request failed.");
        run.Error.ShouldNotContain("certificate", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Closes #3")]
    [InlineData("Closes #7")]
    [InlineData("Closes #9")]
    [InlineData("No reference")]
    public async Task The_token_is_never_written(string body)
    {
        // Arrange
        using var pullRequest = ClosingIssueScenario.OpenPullRequest();
        pullRequest.Body(body);
        pullRequest.OpenIssue(3);
        pullRequest.ClosedIssue(7);
        pullRequest.IssueAnswer(9, HttpStatusCode.OK, $$"""{"number":9,"state":"{{ClosingIssueForge.Token}}","pull_request":null}""");

        // Act
        var run = await pullRequest.Verify();

        // Assert
        var written = run.Output + run.Error;
        written.ShouldNotContain(ClosingIssueForge.Token, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Without_a_token_the_pull_request_is_read_anonymously()
    {
        // Arrange
        using var pullRequest = ClosingIssueScenario.OpenPullRequest();
        using var noToken = new EnvironmentVariableScope("FORGEJO_TOKEN", null);
        pullRequest.Body("Closes #3");
        pullRequest.OpenIssue(3);

        // Act
        var run = await pullRequest.Verify();

        // Assert
        run.ShouldSucceedQuietly();
        pullRequest.Requests.ShouldBe([$"{Own}/pull-2/anonymous", $"{Own}/issue-3/anonymous"]);
    }

    [Fact]
    public async Task A_link_does_not_count_without_a_linked_label()
    {
        // Arrange
        using var pullRequest = ClosingIssueScenario.OpenPullRequest();
        pullRequest.Body("Refs #5");
        pullRequest.OpenIssue(5, "kind/epic");

        // Act
        var run = await pullRequest.Verify();

        // Assert
        run.ShouldFail(2, "Name an open issue with a closing reference such as Closes #12.");
        pullRequest.Requests.ShouldBe([ClosingIssueScenario.PullRequestRead]);
    }

    [Theory]
    [InlineData("Refs #5")]
    [InlineData("ref: #5")]
    [InlineData("Part of #5")]
    public async Task A_link_to_an_open_issue_with_the_linked_label_passes(string body)
    {
        // Arrange
        using var pullRequest = ClosingIssueScenario.OpenPullRequest();
        pullRequest.Body(body);
        pullRequest.OpenIssue(5, "area/ci", "kind/epic");

        // Act
        var run = await pullRequest.Verify("--linked-label", "kind/epic");

        // Assert
        run.ShouldSucceedQuietly();
        run.Output.ShouldBe($"{Own}#5: open issue\nPull request 2 links {Own}#5 without closing an issue.\n");
    }

    [Fact]
    public async Task A_link_to_a_closed_issue_passes_with_a_linked_label_when_the_closing_reference_is_unusable()
    {
        // Arrange
        using var pullRequest = ClosingIssueScenario.OpenPullRequest();
        pullRequest.Body("Closes #404\n\nPart of #7");
        pullRequest.ClosedIssue(7);

        // Act
        var run = await pullRequest.Verify("--linked-label", "kind/epic");

        // Assert
        run.ShouldSucceedQuietly();
        run.Output.ShouldBe($"{Own}#404: not readable\n{Own}#7: closed issue\nPull request 2 links {Own}#7 without closing an issue.\n");
    }

    [Fact]
    public async Task A_link_to_an_open_issue_without_the_linked_label_does_not_count()
    {
        // Arrange
        using var pullRequest = ClosingIssueScenario.OpenPullRequest();
        pullRequest.Body("Refs #6 and refs #8");
        pullRequest.OpenIssue(6, "area/ci");
        pullRequest.OtherPullRequest(8);

        // Act
        var run = await pullRequest.Verify("--linked-label", "kind/epic");

        // Assert
        run.ShouldFail(1, $"No linked issue is closed or has the label kind/epic: {Own}#6 is open without the label, {Own}#8 is a pull request.");
    }

    [Fact]
    public async Task A_usable_closing_reference_decides_before_any_link_is_read()
    {
        // Arrange
        using var pullRequest = ClosingIssueScenario.OpenPullRequest();
        pullRequest.Body("Closes #3, refs #5");
        pullRequest.OpenIssue(3);
        pullRequest.OpenIssue(5, "kind/epic");

        // Act
        var run = await pullRequest.Verify("--linked-label", "kind/epic");

        // Assert
        run.ShouldSucceedQuietly();
        pullRequest.Requests.ShouldBe([ClosingIssueScenario.PullRequestRead, $"{Own}/issue-3/token"]);
    }

    [Fact]
    public async Task The_command_requires_its_four_options()
    {
        // Arrange
        using var pullRequest = ClosingIssueScenario.OpenPullRequest();

        // Act
        var run = await pullRequest.Run(["verify-closing-issue"]);

        // Assert
        run.ShouldFail(1, "Option '--forgejo' is required.");
        run.Error.ShouldContain("Option '--repository' is required.", StringComparison.Ordinal);
        run.Error.ShouldContain("Option '--pull-request' is required.", StringComparison.Ordinal);
        run.Error.ShouldContain("Option '--head' is required.", StringComparison.Ordinal);
        pullRequest.Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_pull_request_without_a_reference_passes_where_that_is_allowed()
    {
        // Arrange
        using var pullRequest = ClosingIssueScenario.OpenPullRequest();
        pullRequest.Body("Tidies the build. No issue tracks it.");

        // Act
        var run = await pullRequest.Verify("--allow-no-reference");

        // Assert
        run.ShouldSucceed("The repository lets a pull request name no issue.");
        run.Output.ShouldContain("Pull request 2 names no issue.", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_reference_to_a_closed_issue_fails_even_where_no_reference_is_allowed()
    {
        // Arrange
        using var pullRequest = ClosingIssueScenario.OpenPullRequest();
        pullRequest.Body("Closes #7");
        pullRequest.ClosedIssue(7);

        // Act
        var run = await pullRequest.Verify("--allow-no-reference");

        // Assert
        run.ExitCode.ShouldBe(1, run.Error);
        run.Error.ShouldContain("#7", StringComparison.Ordinal);
    }
}
