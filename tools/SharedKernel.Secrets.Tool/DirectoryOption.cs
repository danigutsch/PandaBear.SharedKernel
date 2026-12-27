using System.CommandLine;

namespace SharedKernel.Secrets.Tool;

/// <summary>
/// An option that names a directory. An empty or white-space value is a parse error, and a relative path resolves against the working directory.
/// SharedKernel.Android.Tool compiles this file too.
/// </summary>
internal sealed class DirectoryOption : Option<string?>
{
    /// <summary>Creates the option.</summary>
    public DirectoryOption(string name, string workingDirectory)
        : base(name)
    {
        HelpName = "path";
        CustomParser = result => OptionPath.Read(result, Name, result.Tokens is [.., var token] ? token.Value : string.Empty, "directory", workingDirectory);
    }
}
