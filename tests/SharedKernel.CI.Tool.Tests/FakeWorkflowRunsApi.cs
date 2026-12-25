using System.Net;

namespace SharedKernel.CI.Tool.Tests;

/// <summary>Answers requests to the GitHub API with <paramref name="answers"/> in order and records what each request carried.</summary>
internal sealed class FakeWorkflowRunsApi(params (HttpStatusCode Status, string Body)[] answers) : HttpMessageHandler
{
    /// <summary>Gets every request, in arrival order.</summary>
    public List<FakeGitHubRequest> Requests { get; } = [];

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var (status, body) = answers[Requests.Count];
        Requests.Add(new FakeGitHubRequest(request.Method, request.RequestUri!, request.Headers.Authorization?.ToString(), request.Headers.UserAgent.ToString(), null));
        return Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(body) });
    }
}
