using System.Net;
using System.Net.Http.Headers;
using SharedKernel.GitHub;
using SharedKernel.Repositories;

namespace SharedKernel.GitHubApp;

/// <summary>
/// Sends one request to the GitHub API through <see cref="ForgeHttp"/> with the bearer credential of that request, and
/// reports every failure as a <see cref="GitHubAppException"/> that holds a status code at most.
/// </summary>
internal static class GitHubCall
{
    /// <summary>The address that every path is below.</summary>
    internal const string Root = "https://api.github.com/";
    private const int MaxResponseBytes = 1024 * 1024;

    /// <summary>Creates a request for a path below <see cref="Root"/> with an optional JSON body.</summary>
    internal static ForgeRequest Request(HttpMethod method, string path, HttpStatusCode expected, byte[]? json = null) =>
        new(method, new Uri(Root + path), expected) { Body = json };

    private static GitHubAppFailure Kind(HttpStatusCode status) =>
        status is HttpStatusCode.RequestTimeout or HttpStatusCode.TooManyRequests or >= HttpStatusCode.InternalServerError ? GitHubAppFailure.Unreachable : GitHubAppFailure.Refused;

    /// <summary>
    /// Sends the request with a bearer credential and returns the answer when its status is the expected or the handled one.
    /// An answer above 1 MiB is refused, a request is given 30 seconds, and no message repeats what GitHub answered.
    /// </summary>
    /// <param name="client">Sends the request.</param>
    /// <param name="operation">What the request is for, such as <c>branch lookup</c>; it names the request in a failure message.</param>
    /// <param name="request">The request.</param>
    /// <param name="bearer">The JSON Web Token of the App, or an installation token.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <exception cref="GitHubAppException">
    /// GitHub answers another status, which <see cref="GitHubAppException.StatusCode"/> holds, the answer is too large, the
    /// request times out, or the transport fails. <see cref="GitHubAppException.Failure"/> is <see cref="GitHubAppFailure.Refused"/>
    /// for a status that the same request meets again, and <see cref="GitHubAppFailure.Unreachable"/> for every other of these failures.
    /// </exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
    internal static async Task<ForgeAnswer> Send(HttpClient client, string operation, ForgeRequest request, string bearer, CancellationToken cancellationToken)
    {
        var http = new ForgeHttp("GitHub " + operation, MaxResponseBytes, TimeProvider.System, AddHeaders, static (message, status) => new GitHubAppException(message) { StatusCode = status, Failure = Kind(status) });
        try
        {
            return await http.Send(client, request, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is (InvalidOperationException and not GitHubAppException) or TimeoutException)
        {
            throw new GitHubAppException(exception.Message) { Failure = GitHubAppFailure.Unreachable };
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new GitHubAppException($"GitHub {operation} timed out.") { Failure = GitHubAppFailure.Unreachable };
        }

        void AddHeaders(HttpRequestHeaders headers)
        {
            headers.Authorization = new AuthenticationHeaderValue("Bearer", bearer);
            GitHubApiClient.AddApiHeaders(headers);
        }
    }
}
