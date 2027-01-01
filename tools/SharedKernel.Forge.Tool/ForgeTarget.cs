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
        Forge = new ForgeOption("Address of the Forgejo instance, such as https://codeberg.org, that hosts --repository. Without it, https://<host> of the remote that the configuration names. With this option its token comes from FORGEJO_TOKEN; otherwise, and without the variable, from the credential that git holds for the instance.", ForgeKind.Forgejo);
        Repository = new RepositoryOption("Repository whose pull requests are landed. Without it, the owner/name of the remote that the configuration names.");
        Root = new RootOption(workingDirectory, "Clone of the repository, which holds .config/sharedkernel-forge.json and the worktrees of the branches.");
        Force = new Option<bool>("--force") { Description = "Change the forge and the branches. Without it, the command only previews." };
    }

    /// <summary>Gets <c>--forge</c>.</summary>
    public ForgeOption Forge { get; }

    /// <summary>Gets <c>--repository</c>.</summary>
    public RepositoryOption Repository { get; }

    /// <summary>Gets <c>--root</c>.</summary>
    public RootOption Root { get; }

    /// <summary>Gets <c>--force</c>.</summary>
    public Option<bool> Force { get; }

    /// <summary>Adds the options to <paramref name="command"/>.</summary>
    public void AddTo(Command command)
    {
        command.Options.Add(Forge);
        command.Options.Add(Repository);
        command.Options.Add(Root);
        command.Options.Add(Force);
    }

    /// <summary>
    /// Finds the forge repository and its token. An option that is not given is read from the URL of the remote that
    /// <paramref name="policy"/> names. The token is <c>FORGEJO_TOKEN</c> when <c>--forge</c> names the instance it is for,
    /// and otherwise the credential that git holds for the forge.
    /// </summary>
    /// <exception cref="InvalidDataException">
    /// The remote does not name a repository of a Forgejo instance, the credential of git is not usable, or <c>--force</c> is given and
    /// there is no token.
    /// </exception>
    public async Task<ForgejoDestination> Resolve(ParseResult parseResult, ForgeCommandLine services, string root, TrainPolicy policy, CancellationToken ct)
    {
        var forgejo = parseResult.GetValue(Forge)?.Server;
        var repository = parseResult.GetValue(Repository);

        // WHY: the variable names no host. Only the operator may say which instance receives it; a remote may not,
        // because a clone of a foreign repository has a foreign remote. The credential of git is bound to its host.
        var token = forgejo is null ? null : ForgejoToken.Find(services.GetEnvironmentVariable);
        var source = "token from FORGEJO_TOKEN";
        if (forgejo is null || repository is null)
        {
            var read = await GitRemoteAddress.Read(services.AskGit, root, policy.Remote, ct).ConfigureAwait(false);
            if (forgejo is null && ForgeAddress.FromServer(read.Forgejo) is not { Kind: ForgeKind.Forgejo })
            {
                throw new InvalidDataException($"The Git remote '{policy.Remote}' is not on a Forgejo instance, and this command works only on Forgejo.");
            }

            forgejo ??= read.Forgejo;
            repository ??= read.Repository;
        }

        if (token is null)
        {
            token = await GitCredential.Find(services.AskGit, root, forgejo, ct).ConfigureAwait(false);
            source = token is null ? "no token" : "token from the git credential of the forge";
        }

        return token is null && parseResult.GetValue(Force)
            ? throw new InvalidDataException($"No token was found: git has no credential for {forgejo}, and FORGEJO_TOKEN is used only with --forge, which names the instance that it is for. A command with --force changes the forge and needs a token with write access to the repository.")
            : new ForgejoDestination(forgejo, repository, token, source);
    }
}
