using System.CommandLine;

namespace SharedKernel.GitHubApp.Tool;

/// <summary>The <c>--directory</c> option: where the credential files are. The command line always names it, so no key is read from or written to a place that nobody named.</summary>
internal sealed class DirectoryOption : Option<string>
{
    /// <summary>Creates the option.</summary>
    /// <param name="hasAlternative">Whether <c>--token-file</c> can take its place. Without an alternative the option is required.</param>
    public DirectoryOption(bool hasAlternative)
        : base("--directory")
    {
        Description = "Directory that holds github-app.pem and github-app.json." + (hasAlternative ? " Required without --token-file." : "");
        HelpName = "dir";
        Required = !hasAlternative;
        Validators.Add(static result =>
        {
            if (string.IsNullOrWhiteSpace(result.GetValueOrDefault<string>()))
            {
                result.AddError("--directory requires a directory path.");
            }
        });
    }

    /// <summary>Returns the credential files in the directory that the option names.</summary>
    /// <exception cref="GitHubAppException">The option is absent, or its path is refused.</exception>
    public CredentialFiles Resolve(ParseResult parseResult, GitHubAppEnvironment environment)
    {
        var value = parseResult.GetValue(this) ?? throw CommandRun.Invalid("Pass --directory <dir>, the directory that holds github-app.pem and github-app.json, or --token-file <file>.");
        return new CredentialFiles(HomePath.Resolve(value, environment));
    }
}
