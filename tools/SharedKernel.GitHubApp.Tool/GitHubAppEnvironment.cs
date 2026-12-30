namespace SharedKernel.GitHubApp.Tool;

/// <summary>What the commands take from the machine, so that tests can replace it.</summary>
/// <param name="WorkingDirectory">The directory that relative paths resolve from and that <c>git</c> runs in.</param>
/// <param name="HomeDirectory">The home directory, which holds the token file of <c>token --config</c>.</param>
/// <param name="CreateClient">Creates the client that talks to GitHub; the command disposes it.</param>
/// <param name="Time">Tells the issue time of a JSON Web Token.</param>
/// <param name="ReadVariable">Reads an environment variable of the caller.</param>
internal sealed record GitHubAppEnvironment(string WorkingDirectory, string HomeDirectory, Func<HttpClient> CreateClient, TimeProvider Time, Func<string, string?> ReadVariable);
