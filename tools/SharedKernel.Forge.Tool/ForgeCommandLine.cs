using System.CommandLine;

namespace SharedKernel.Forge.Tool;

/// <summary>Builds the <c>forge</c> command tree.</summary>
internal static class ForgeCommandLine
{
    /// <summary>Creates the root command.</summary>
    /// <param name="workingDirectory">The absolute directory that <c>--root</c> defaults to.</param>
    /// <param name="services">What the commands take from the machine.</param>
    /// <exception cref="ArgumentNullException"><paramref name="workingDirectory"/> or <paramref name="services"/> is <see langword="null"/>.</exception>
    public static RootCommand Create(string workingDirectory, ForgeToolServices services)
    {
        ArgumentNullException.ThrowIfNull(workingDirectory);
        ArgumentNullException.ThrowIfNull(services);
        var root = new RootCommand("Lands the pull requests of a Forgejo repository as a merge train, and views, submits, restacks and lands stacks of pull requests with one round of checks. Also creates the accounts of coding agents. Every command previews unless --force is given.");
        root.Directives.Add(new DiagramDirective());
        root.Subcommands.Add(TrainCommand.Create(workingDirectory, services));
        root.Subcommands.Add(StackCommands.Create(workingDirectory, services));
        root.Subcommands.Add(AccountCommands.Create(services));
        return root;
    }
}
