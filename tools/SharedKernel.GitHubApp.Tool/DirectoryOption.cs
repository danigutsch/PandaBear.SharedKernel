using System.CommandLine;

namespace SharedKernel.GitHubApp.Tool;

/// <summary>The <c>--directory</c> option: where the credential files are, by default <c>.secrets/agent-vm</c> in the home directory.</summary>
internal sealed class DirectoryOption : Option<string>
{
    /// <summary>Creates the option.</summary>
    public DirectoryOption()
        : base("--directory")
    {
        Description = "Directory that holds github-app.pem and github-app.json. Defaults to ~/.secrets/agent-vm.";
        HelpName = "dir";
        Validators.Add(static result =>
        {
            if (string.IsNullOrWhiteSpace(result.GetValueOrDefault<string>()))
            {
                result.AddError("--directory requires a directory path.");
            }
        });
    }

    /// <summary>Returns the credential files that the option or the default names.</summary>
    public CredentialFiles Resolve(ParseResult parseResult, GitHubAppEnvironment environment)
    {
        var value = parseResult.GetValue(this) ?? CredentialFiles.DefaultDirectory(environment.HomeDirectory);
        return new CredentialFiles(Path.GetFullPath(value, environment.WorkingDirectory));
    }
}
