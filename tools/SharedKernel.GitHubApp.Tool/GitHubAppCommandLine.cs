using System.CommandLine;

namespace SharedKernel.GitHubApp.Tool;

/// <summary>Builds the <c>github-app</c> command tree.</summary>
internal static class GitHubAppCommandLine
{
    /// <summary>
    /// Creates the configuration of an invocation. A canceled command gets the time that <see cref="LiveVerifier.CleanupTime"/>
    /// names, and five seconds more, to remove what it created on the remote before the process ends.
    /// </summary>
    public static InvocationConfiguration Invocation() => new() { ProcessTerminationTimeout = LiveVerifier.CleanupTime + TimeSpan.FromSeconds(5) };

    /// <summary>Creates the root command.</summary>
    /// <exception cref="ArgumentNullException"><paramref name="environment"/> is <see langword="null"/>.</exception>
    public static RootCommand Create(GitHubAppEnvironment environment)
    {
        ArgumentNullException.ThrowIfNull(environment);
        var root = new RootCommand("Stores GitHub App credentials, mints narrowed installation tokens, publishes local commits that GitHub signs, merges one published branch into another, and adds a maintainer's own commits to a published branch.");
        root.Directives.Add(new DiagramDirective());
        root.Subcommands.Add(InitCommand.Create(environment));
        root.Subcommands.Add(StatusCommand.Create(environment));
        root.Subcommands.Add(TokenCommand.Create(environment));
        root.Subcommands.Add(PublishCommand.Create(environment));
        root.Subcommands.Add(MergeCommand.Create(environment));
        root.Subcommands.Add(AddCommitCommand.Create(environment));
        root.Subcommands.Add(VerifyLiveCommand.Create(environment));
        return root;
    }
}
