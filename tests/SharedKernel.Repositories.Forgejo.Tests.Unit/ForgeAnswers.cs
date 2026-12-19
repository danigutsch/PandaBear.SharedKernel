namespace SharedKernel.Repositories.Forgejo.Tests.Unit;

/// <summary>Builds the parts of Forgejo's issue and pull request answers that the stores read.</summary>
internal static class ForgeAnswers
{
    /// <summary>An issue with one label.</summary>
    internal static string Issue(int number, string label = "agent: ready") =>
        $$"""{ "number": {{number}}, "title": "Title {{number}}", "body": "Body", "state": "open", "user": { "login": "octocat" }, "labels": [{ "name": "{{label}}" }], "html_url": "https://forge.example/owner/name/issues/{{number}}", "pull_request": null }""";

    /// <summary>A pull request for a branch of a repository.</summary>
    internal static string PullRequest(int number, string head, string repository = "owner/name", bool draft = true) =>
        $$"""{ "number": {{number}}, "title": "WIP: Title", "draft": {{(draft ? "true" : "false")}}, "html_url": "https://forge.example/owner/name/pulls/{{number}}", "head": { "ref": "{{head}}", "repo": { "full_name": "{{repository}}" } }, "base": { "ref": "main" } }""";
}
