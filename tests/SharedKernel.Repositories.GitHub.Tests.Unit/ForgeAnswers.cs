using System.Net.Http.Headers;

namespace SharedKernel.Repositories.GitHub.Tests.Unit;

/// <summary>Builds the parts of GitHub's issue and pull request answers that the stores read.</summary>
internal static class ForgeAnswers
{
    /// <summary>An issue with one label.</summary>
    internal static string Issue(int number, string label = "agent: ready", string extra = "") =>
        $$"""{ "number": {{number}}, "title": "Title {{number}}", "body": "Body", "state": "open", "user": { "login": "octocat" }, "labels": [{ "name": "{{label}}" }], "html_url": "https://github.com/owner/name/issues/{{number}}"{{extra}} }""";

    /// <summary>A page of the issue list with an entity tag.</summary>
    internal static HttpResponseMessage TaggedPage(string entityTag, IEnumerable<int> numbers)
    {
        var page = HttpResponseFactory.Json("[" + string.Join(',', numbers.Select(static number => Issue(number))) + "]");
        page.Headers.ETag = new EntityTagHeaderValue($"\"{entityTag}\"");
        return page;
    }

    /// <summary>A closed issue without a body, whose author deleted the account.</summary>
    internal static string ClosedIssueWithoutAuthor(int number) =>
        $$"""{ "number": {{number}}, "title": "Title", "body": null, "state": "closed", "user": null, "labels": [], "html_url": "https://github.com/owner/name/issues/{{number}}" }""";

    /// <summary>A draft pull request for a branch of a repository.</summary>
    internal static string PullRequest(int number, string head, string repository = "owner/name", bool draft = true) =>
        $$"""{ "number": {{number}}, "title": "Title", "draft": {{(draft ? "true" : "false")}}, "html_url": "https://github.com/owner/name/pull/{{number}}", "head": { "ref": "{{head}}", "repo": { "full_name": "{{repository}}" } }, "base": { "ref": "main" } }""";
}
