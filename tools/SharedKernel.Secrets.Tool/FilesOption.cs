using System.CommandLine;

namespace SharedKernel.Secrets.Tool;

/// <summary>An option that names a file each time it is given. An empty or white-space value is a parse error, and a relative path resolves against the working directory.</summary>
internal sealed class FilesOption : Option<string[]>
{
    /// <summary>Creates the option.</summary>
    public FilesOption(string name, string workingDirectory)
        : base(name)
    {
        HelpName = "path";
        AllowMultipleArgumentsPerToken = false;
        CustomParser = result => [.. result.Tokens.Select(token => OptionPath.Read(result, Name, token.Value, "file", workingDirectory)).OfType<string>()];
    }
}
