using System.CommandLine;

namespace SharedKernel.GitHubApp.Tool;

/// <summary>Builds the <c>github-app</c> command tree.</summary>
internal static class GitHubAppCommandLine
{
    /// <summary>Creates the root command.</summary>
    /// <exception cref="ArgumentNullException"><paramref name="environment"/> is <see langword="null"/>.</exception>
    public static RootCommand Create(GitHubAppEnvironment environment)
    {
        ArgumentNullException.ThrowIfNull(environment);
        var root = new RootCommand("Stores GitHub App credentials, mints narrowed installation tokens, and publishes local commits that GitHub signs.");
        root.Directives.Add(new DiagramDirective());
        root.Subcommands.Add(InitCommand.Create(environment));
        root.Subcommands.Add(StatusCommand.Create(environment));
        root.Subcommands.Add(TokenCommand.Create(environment));
        root.Subcommands.Add(PublishCommand.Create(environment));
        root.Subcommands.Add(VerifyLiveCommand.Create(environment));
        return root;
    }
}
