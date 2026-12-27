using SharedKernel.Forge.Forgejo;

namespace SharedKernel.Forge.Tool;

/// <summary>The forge repository that a command works on, and the token it holds for it. The token is in no message.</summary>
internal sealed class ForgeDestination(Uri forgejo, string repository, string? token, string tokenSource)
{
    /// <summary>Gets the address of the Forgejo instance.</summary>
    public Uri Forgejo { get; } = forgejo;

    /// <summary>Gets the repository as <c>owner/name</c>.</summary>
    public string Repository { get; } = repository;

    /// <summary>Gets one line that says which repository, which forge, and where the token came from.</summary>
    public string Summary { get; } = $"{repository} at {forgejo}: {tokenSource}";

    /// <summary>Creates the forge of the repository.</summary>
    public ForgejoPullRequestForge CreateForge(ForgeToolServices services) =>
        new(services.CreateHandler(), Forgejo, Repository, ForgeToolServices.UserAgent, token);
}
