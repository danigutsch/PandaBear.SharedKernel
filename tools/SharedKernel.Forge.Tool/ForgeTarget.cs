using System.CommandLine;
using SharedKernel.CommandLine;
using SharedKernel.Forge.Forgejo;
using SharedKernel.Forgejo;

namespace SharedKernel.Forge.Tool;

/// <summary>The options that name the forge repository and the clone, which every command has.</summary>
internal sealed class ForgeTarget
{
    /// <summary>Creates the options, with <paramref name="workingDirectory"/> as the default root.</summary>
    public ForgeTarget(string workingDirectory)
    {
        Forgejo = new ForgejoOption("Forgejo instance, such as https://codeberg.org, that hosts --repository. Its token comes from FORGEJO_TOKEN.") { Required = true };
        Repository = new RepositoryOption("Forgejo repository whose pull requests are landed.") { Required = true };
        Root = new RootOption(workingDirectory, "Clone of the repository, which holds .config/sharedkernel-forge.json and the worktrees of the branches.");
        Force = new Option<bool>("--force") { Description = "Change the forge and the branches. Without it, the command only previews." };
    }

    /// <summary>Gets <c>--forgejo</c>.</summary>
    public ForgejoOption Forgejo { get; }

    /// <summary>Gets <c>--repository</c>.</summary>
    public RepositoryOption Repository { get; }

    /// <summary>Gets <c>--root</c>.</summary>
    public RootOption Root { get; }

    /// <summary>Gets <c>--force</c>.</summary>
    public Option<bool> Force { get; }

    /// <summary>Adds the options to <paramref name="command"/>.</summary>
    public void AddTo(Command command)
    {
        command.Options.Add(Forgejo);
        command.Options.Add(Repository);
        command.Options.Add(Root);
        command.Options.Add(Force);
    }

    /// <summary>Creates the forge of the parsed repository. A command that acts needs a token.</summary>
    /// <exception cref="InvalidDataException"><c>--force</c> is given and <c>FORGEJO_TOKEN</c> is not set.</exception>
    public ForgejoPullRequestForge CreateForge(ParseResult parseResult, ForgeToolServices services)
    {
        var token = ForgejoToken.Find(services.GetEnvironmentVariable);
        if (token is null && parseResult.GetValue(Force))
        {
            throw new InvalidDataException("FORGEJO_TOKEN is not set. A command with --force changes the forge and needs a token with write access to the repository.");
        }

        return new ForgejoPullRequestForge(
            services.CreateHandler(),
            parseResult.GetRequiredValue(Forgejo),
            parseResult.GetRequiredValue(Repository),
            ForgeToolServices.UserAgent,
            token);
    }
}
