using System.Globalization;
using System.Net;
using System.Net.Http.Headers;

namespace SharedKernel.Forge.Forgejo.Tests.Unit;

/// <summary>A Forgejo adapter for <c>owner/name</c> whose answers are queued by the test.</summary>
internal sealed class ForgejoScenario : IDisposable
{
    /// <summary>Gets the queued answers and the requests that were sent.</summary>
    public TestHttpMessageHandler Handler { get; } = new();

    /// <summary>Gets the adapter.</summary>
    public ForgejoPullRequestForge Forge => field ??= new ForgejoPullRequestForge(Handler, new Uri("https://forge.example/"), "owner/name", new ProductInfoHeaderValue("test", "1"), "secret");

    /// <summary>A pull request whose head is in the repository with id <paramref name="headRepository"/>; the base repository has id 1.</summary>
    public static string PullRequest(long number, string head = "feat/a", string headRepository = "1") =>
        string.Create(CultureInfo.InvariantCulture, $$"""{ "number": {{number}}, "title": "feat: change", "body": null, "mergeable": true, "head": { "ref": "{{head}}", "sha": "abc{{number}}", "repo_id": {{headRepository}} }, "base": { "ref": "main", "sha": "def", "repo_id": 1 } }""");

    /// <summary>Queues a JSON answer with status 200 and an <c>X-Total-Count</c> header.</summary>
    public void EnqueuePage(string json, int total)
    {
        var response = HttpResponseFactory.Json(json, HttpStatusCode.OK);
        response.Headers.Add("X-Total-Count", total.ToString(CultureInfo.InvariantCulture));
        Handler.Enqueue(response);
    }

    /// <inheritdoc />
    public void Dispose()
    {
        Forge.Dispose();
        Handler.Dispose();
    }
}
