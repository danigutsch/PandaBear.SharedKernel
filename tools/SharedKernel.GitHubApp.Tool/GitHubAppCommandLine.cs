using System.CommandLine;
using System.Net.Http.Headers;
using SharedKernel.GitHub;

namespace SharedKernel.GitHubApp.Tool;

/// <summary>Builds the <c>github-app</c> command tree over what the commands take from the machine, so that tests can replace it.</summary>
internal sealed class GitHubAppCommandLine
{
    /// <summary>Gets the directory that relative paths resolve from and that <c>git</c> runs in.</summary>
    public string WorkingDirectory { get; init; } = Environment.CurrentDirectory;

    /// <summary>Gets the home directory, which holds the token file of <c>token --config</c>. It is empty when the account has none.</summary>
    public string HomeDirectory { get; init; } = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

    /// <summary>Gets what creates the client that talks to GitHub, which the command disposes. The default follows no redirect, so a credential never reaches another address.</summary>
    public Func<HttpClient> CreateClient { get; init; } = static () =>
        GitHubApiClient.Create(new SocketsHttpHandler { AllowAutoRedirect = false }, new ProductInfoHeaderValue("sharedkernel-github-app", "1.0"), null);

    /// <summary>Gets the clock that tells the issue time of a JSON Web Token.</summary>
    public TimeProvider Time { get; init; } = TimeProvider.System;

    /// <summary>Gets what reads an environment variable of the caller, or returns <see langword="null"/>.</summary>
    public Func<string, string?> ReadVariable { get; init; } = Environment.GetEnvironmentVariable;

    /// <summary>
    /// Creates the configuration of an invocation. A canceled command gets the time that <see cref="LiveVerifier.CleanupTime"/>
    /// names, and five seconds more, to remove what it created on the remote before the process ends.
    /// </summary>
    public static InvocationConfiguration Invocation() => new() { ProcessTerminationTimeout = LiveVerifier.CleanupTime + TimeSpan.FromSeconds(5) };

    /// <summary>Creates the root command.</summary>
    public RootCommand Create()
    {
        var root = new RootCommand("Stores GitHub App credentials, mints narrowed installation tokens, publishes local commits that GitHub signs, merges one published branch into another, and adds a maintainer's own commits to a published branch.");
        root.Directives.Add(new DiagramDirective());
        root.Subcommands.Add(InitCommand.Create(this));
        root.Subcommands.Add(StatusCommand.Create(this));
        root.Subcommands.Add(TokenCommand.Create(this));
        root.Subcommands.Add(PublishCommand.Create(this));
        root.Subcommands.Add(MergeCommand.Create(this));
        root.Subcommands.Add(AddCommitCommand.Create(this));
        root.Subcommands.Add(VerifyLiveCommand.Create(this));
        return root;
    }

    /// <summary>Returns the absolute path that an option names, as <see cref="HomePath.Resolve"/>.</summary>
    /// <exception cref="GitHubAppException">As <see cref="HomePath.Resolve"/>.</exception>
    public string FullPath(string value) => HomePath.Resolve(value, HomeDirectory, WorkingDirectory);
}
