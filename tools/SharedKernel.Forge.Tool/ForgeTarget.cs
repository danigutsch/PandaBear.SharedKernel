using System.CommandLine;
using SharedKernel.CommandLine;
using SharedKernel.Forgejo;

namespace SharedKernel.Forge.Tool;

/// <summary>The options that name the forge repository and the clone, which every command has.</summary>
internal sealed class ForgeTarget
{
    /// <summary>Creates the options, with <paramref name="workingDirectory"/> as the default root.</summary>
    public ForgeTarget(string workingDirectory)
    {
        Forgejo = new ForgejoOption("Forgejo instance, such as https://codeberg.org, that hosts --repository. Defaults to https://<host> of the remote that the configuration names. With this option its token comes from FORGEJO_TOKEN; otherwise, and without the variable, from the credential that git holds for the instance.");
        Repository = new RepositoryOption("Forgejo repository whose pull requests are landed. Defaults to the owner/name of the remote that the configuration names.");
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

    /// <summary>
    /// Finds the forge repository and its token. An option that is not given is read from the URL of the remote that
    /// <paramref name="policy"/> names. The token is <c>FORGEJO_TOKEN</c> when <c>--forgejo</c> names the instance it is for,
    /// and otherwise the credential that git holds for the forge.
    /// </summary>
    /// <exception cref="InvalidDataException">
    /// The remote does not name a forge repository, the credential of git is not usable, or <c>--force</c> is given and
    /// there is no token.
    /// </exception>
    public async Task<ForgeDestination> Resolve(ParseResult parseResult, ForgeToolServices services, string root, TrainPolicy policy, CancellationToken cancellationToken)
    {
        var forgejo = parseResult.GetValue(Forgejo);
        var repository = parseResult.GetValue(Repository);

        // WHY: the variable names no host. Only the operator may say which instance receives it; a remote may not,
        // because a clone of a foreign repository has a foreign remote. The credential of git is bound to its host.
        var token = forgejo is null ? null : ForgejoToken.Find(services.GetEnvironmentVariable);
        var source = "token from FORGEJO_TOKEN";
        if (forgejo is null || repository is null)
        {
            var read = await RemoteAddress.Read(services, root, policy.Remote, cancellationToken).ConfigureAwait(false);
            forgejo ??= read.Forgejo;
            repository ??= read.Repository;
        }

        if (token is null)
        {
            token = await GitCredential.Find(services, root, forgejo, cancellationToken).ConfigureAwait(false);
            source = token is null ? "no token" : "token from the git credential of the forge";
        }

        return token is null && parseResult.GetValue(Force)
            ? throw new InvalidDataException($"No token was found: git has no credential for {forgejo}, and FORGEJO_TOKEN is used only with --forgejo, which names the instance that it is for. A command with --force changes the forge and needs a token with write access to the repository.")
            : new ForgeDestination(forgejo, repository, token, source);
    }
}
