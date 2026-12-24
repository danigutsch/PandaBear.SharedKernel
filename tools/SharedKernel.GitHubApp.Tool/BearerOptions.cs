using System.CommandLine;
using System.Net;

namespace SharedKernel.GitHubApp.Tool;

/// <summary>Where a command that writes to a repository takes its token from: a token file, or the credential files that mint one.</summary>
/// <param name="Directory">The credential directory option.</param>
/// <param name="Source">The token file option.</param>
internal sealed record BearerOptions(DirectoryOption Directory, TokenFileOption Source)
{
    private const string Permissions = "contents=write,metadata=read";

    /// <summary>Returns the absolute path of the token file, or <see langword="null"/> when a token is minted.</summary>
    /// <exception cref="GitHubAppException">Both options are given.</exception>
    public string? TokenFilePath(ParseResult parseResult, GitHubAppEnvironment environment) => Source.Resolve(parseResult, environment, Directory);

    /// <summary>
    /// Runs <paramref name="send"/> with a client and the token of the token file or, without one, a token minted for
    /// <paramref name="repository"/>. A token file that GitHub refuses adds a hint to refresh it.
    /// </summary>
    /// <param name="parseResult">The parsed command line.</param>
    /// <param name="environment">The machine.</param>
    /// <param name="repository">The repository as <c>owner/name</c>.</param>
    /// <param name="send">What to do with the client and the token.</param>
    /// <param name="cancellationToken">Cancels the mint request.</param>
    /// <exception cref="GitHubAppException">The token file is unusable, the credentials are, or a request is refused.</exception>
    public async Task<int> Run(ParseResult parseResult, GitHubAppEnvironment environment, string repository, Func<HttpClient, string, Task<int>> send, CancellationToken cancellationToken)
    {
        var tokenFile = TokenFilePath(parseResult, environment);
        using var client = environment.CreateClient();
        var token = tokenFile is null
            ? await Mint(parseResult, environment, client, repository, cancellationToken).ConfigureAwait(false)
            : TokenFile.Read(tokenFile);
        try
        {
            return await send(client, token).ConfigureAwait(false);
        }
        catch (GitHubAppException exception) when (tokenFile is not null && exception.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden or HttpStatusCode.NotFound)
        {
            throw new GitHubAppException($"{exception.Message} The token of '{tokenFile}' is expired or does not reach the repository; refresh the token file and run the command again.", exception) { StatusCode = exception.StatusCode, Failure = exception.Failure };
        }
    }

    private async Task<string> Mint(ParseResult parseResult, GitHubAppEnvironment environment, HttpClient client, string repository, CancellationToken cancellationToken)
    {
        using var identity = Directory.Resolve(parseResult, environment).Load();
        var name = repository[(repository.IndexOf('/', StringComparison.Ordinal) + 1)..];
        return await InstallationToken.Mint(client, identity, TokenPermissions.Parse(Permissions), environment.Time, [name], cancellationToken).ConfigureAwait(false);
    }
}
