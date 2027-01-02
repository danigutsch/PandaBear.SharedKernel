using System.Net.Http.Headers;
using SharedKernel.GitHub;

namespace SharedKernel.Repositories.GitHub;

/// <summary>Creates the GitHub connections that commands use, reading the token from the process environment.</summary>
public static class GitHubConnections
{
    /// <summary>
    /// Creates a connection that borrows <paramref name="client"/> when it is given, or otherwise authenticates with
    /// <c>GH_TOKEN</c> or <c>GITHUB_TOKEN</c> when an operation first needs it.
    /// </summary>
    /// <param name="client">The client that the caller supplies, or <see langword="null"/>.</param>
    /// <param name="userAgent">The product that names the caller.</param>
    /// <param name="operation">Description of the operation, used in the missing-token message.</param>
    /// <exception cref="ArgumentNullException">A required argument is <see langword="null"/>.</exception>
    public static GitHubConnection FromEnvironment(HttpClient? client, ProductInfoHeaderValue userAgent, string operation)
    {
        ArgumentNullException.ThrowIfNull(userAgent);
        ArgumentNullException.ThrowIfNull(operation);
        return Create(
            client,
            userAgent,
            GitHubToken.Find(Environment.GetEnvironmentVariable),
            $"Set GH_TOKEN or GITHUB_TOKEN before running authenticated GitHub {operation}.");
    }

    /// <summary>
    /// Creates a connection that borrows <paramref name="client"/> when it is given, or otherwise authenticates with
    /// <c>GITHUB_TOKEN</c> only, as the GitHub Actions workflow token.
    /// </summary>
    /// <param name="client">The client that the caller supplies, or <see langword="null"/>.</param>
    /// <param name="userAgent">The product that names the caller.</param>
    /// <param name="operation">Description of the operation, used in the missing-token message.</param>
    /// <exception cref="ArgumentNullException">A required argument is <see langword="null"/>.</exception>
    public static GitHubConnection FromGitHubToken(HttpClient? client, ProductInfoHeaderValue userAgent, string operation)
    {
        ArgumentNullException.ThrowIfNull(userAgent);
        ArgumentNullException.ThrowIfNull(operation);
        return Create(
            client,
            userAgent,
            Environment.GetEnvironmentVariable("GITHUB_TOKEN"),
            $"Set GITHUB_TOKEN before running authenticated GitHub {operation}.");
    }

    /// <summary>Creates an owned GitHub client for reads that can use the public API without a token.</summary>
    /// <param name="userAgent">The product that names the caller.</param>
    /// <exception cref="ArgumentNullException">A required argument is <see langword="null"/>.</exception>
    public static HttpClient CreateReadClient(ProductInfoHeaderValue userAgent)
    {
        ArgumentNullException.ThrowIfNull(userAgent);
        return CreateClient(userAgent, GitHubToken.Find(Environment.GetEnvironmentVariable));
    }

    /// <summary>Creates an owned GitHub client that never sends a token, for public data.</summary>
    /// <param name="userAgent">The product that names the caller.</param>
    /// <exception cref="ArgumentNullException">A required argument is <see langword="null"/>.</exception>
    public static HttpClient CreateAnonymousClient(ProductInfoHeaderValue userAgent)
    {
        ArgumentNullException.ThrowIfNull(userAgent);
        return CreateClient(userAgent, token: null);
    }

    private static HttpClient CreateClient(ProductInfoHeaderValue userAgent, string? token)
    {
        var handler = CreateHandler();
        try
        {
            return GitHubApiClient.Create(handler, userAgent, token);
        }
        catch
        {
            handler.Dispose();
            throw;
        }
    }

    private static GitHubConnection Create(HttpClient? client, ProductInfoHeaderValue userAgent, string? token, string missingTokenMessage)
    {
        if (client is not null)
        {
            return new GitHubConnection(client);
        }

        var handler = CreateHandler();
        try
        {
            return new GitHubConnection(handler, userAgent, token, missingTokenMessage);
        }
        catch
        {
            handler.Dispose();
            throw;
        }
    }

    private static HttpClientHandler CreateHandler() => new() { AllowAutoRedirect = false, CheckCertificateRevocationList = true };
}
