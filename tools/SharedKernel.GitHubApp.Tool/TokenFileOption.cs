using System.CommandLine;

namespace SharedKernel.GitHubApp.Tool;

/// <summary>The <c>--token-file</c> option: a file that holds a token, used instead of the credential files.</summary>
internal sealed class TokenFileOption : Option<string>
{
    /// <summary>Creates the option.</summary>
    public TokenFileOption()
        : base("--token-file")
    {
        Description = "File with mode 0600 that holds an installation token. With it the command reads no credential directory and mints nothing; status judges the file without reading it. Not with --directory.";
        HelpName = "file";
        Validators.Add(static result =>
        {
            if (string.IsNullOrWhiteSpace(result.GetValueOrDefault<string>()))
            {
                result.AddError("--token-file requires a file path.");
            }
        });
    }

    /// <summary>Returns the absolute path of the token file, or <see langword="null"/> when the option is absent.</summary>
    /// <exception cref="GitHubAppException"><paramref name="directory"/> is given too, or the path is refused.</exception>
    public string? Resolve(ParseResult parseResult, GitHubAppEnvironment environment, DirectoryOption directory)
    {
        if (parseResult.GetValue(this) is not { } value)
        {
            return null;
        }

        return parseResult.GetValue(directory) is null
            ? HomePath.Resolve(value, environment)
            : throw CommandRun.Invalid("Pass --token-file or --directory, not both: with a token file no credential directory is read.");
    }
}
