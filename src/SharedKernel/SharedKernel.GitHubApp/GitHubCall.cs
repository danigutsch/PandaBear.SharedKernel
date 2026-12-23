using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using SharedKernel.GitHub;
using SharedKernel.IO;

namespace SharedKernel.GitHubApp;

/// <summary>Sends one request to the GitHub API and reports a failure by its status code only.</summary>
internal static class GitHubCall
{
    /// <summary>The address that every path is below.</summary>
    internal const string Root = "https://api.github.com/";
    private const int MaxResponseBytes = 1024 * 1024;

    /// <summary>Sends the request with a bearer credential and returns the answer when its status is one of <paramref name="accepted"/>.</summary>
    /// <exception cref="GitHubAppException">GitHub answers another status, the answer is too large, or the transport fails.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
    internal static async Task<ApiAnswer> Send(HttpClient client, ApiRequest request, string bearer, IReadOnlyCollection<HttpStatusCode> accepted, CancellationToken cancellationToken)
    {
        using var message = Build(request, bearer);
        try
        {
            using var response = await client.SendAsync(message, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
            if (!accepted.Contains(response.StatusCode))
            {
                throw new GitHubAppException(string.Create(CultureInfo.InvariantCulture, $"GitHub refused the {request.Operation} request: HTTP {(int)response.StatusCode}.")) { StatusCode = response.StatusCode };
            }

            var content = await BoundedReader.ReadContent(response.Content, MaxResponseBytes, cancellationToken).ConfigureAwait(false)
                ?? throw new GitHubAppException($"GitHub's answer to the {request.Operation} request is too large.");
            return new ApiAnswer(response.StatusCode, content);
        }
        catch (HttpRequestException)
        {
            throw new GitHubAppException($"The {request.Operation} request to GitHub failed.");
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new GitHubAppException($"The {request.Operation} request to GitHub timed out.");
        }
    }

    private static HttpRequestMessage Build(ApiRequest request, string bearer)
    {
        var message = new HttpRequestMessage(request.Method, new Uri(Root + request.Path));
        message.Headers.Authorization = new AuthenticationHeaderValue("Bearer", bearer);
        message.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
        message.Headers.Add("X-GitHub-Api-Version", GitHubApiClient.ApiVersion);
        if (request.Json is not null)
        {
            message.Content = new StringContent(request.Json, Encoding.UTF8, "application/json");
        }

        return message;
    }
}
