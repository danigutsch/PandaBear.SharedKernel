using System.Net.Http.Headers;

namespace SharedKernel.Forge.Forgejo;

/// <summary>The forge repository that a command works on, and the token it holds for it. The token is in no message.</summary>
/// <param name="forgejo">The address of the Forgejo instance.</param>
/// <param name="repository">The repository as <c>owner/name</c>.</param>
/// <param name="token">The token, or <see langword="null"/> for none.</param>
/// <param name="tokenSource">Where the token came from, for <see cref="Summary"/>.</param>
public sealed class ForgejoDestination(Uri forgejo, string repository, string? token, string tokenSource)
{
    /// <summary>Gets the address of the Forgejo instance.</summary>
    public Uri Forgejo { get; } = forgejo;

    /// <summary>Gets the repository as <c>owner/name</c>.</summary>
    public string Repository { get; } = repository;

    /// <summary>Gets one line that says which repository, which forge, and where the token came from.</summary>
    public string Summary { get; } = $"{repository} at {forgejo}: {tokenSource}";

    /// <summary>Creates the forge of the repository.</summary>
    /// <param name="handler">The handler, which the forge disposes. It must follow no redirect, so the token never reaches another address.</param>
    /// <param name="userAgent">The user agent of every request.</param>
    /// <returns>The forge, which the caller disposes.</returns>
    public ForgejoPullRequestForge CreateForge(HttpMessageHandler handler, ProductInfoHeaderValue userAgent) =>
        new(handler, Forgejo, Repository, userAgent, token);
}
