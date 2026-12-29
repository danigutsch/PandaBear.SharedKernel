using System.CommandLine;

namespace SharedKernel.GitHubApp.Tool;

/// <summary>The client id of the GitHub App, which GitHub accepts in place of the App id.</summary>
internal sealed class ClientIdOption : Option<string?>
{
    /// <summary>Creates the option.</summary>
    public ClientIdOption()
        : base("--client-id")
    {
        Description = "The client id of the GitHub App, in place of --app-id. GitHub is asked for the App id.";
        HelpName = "id";
    }
}
