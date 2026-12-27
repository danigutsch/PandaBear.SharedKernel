using System.CommandLine;
using System.CommandLine.Parsing;

namespace SharedKernel.Secrets.Tool;

/// <summary>
/// An option that names a directory. Like <c>--root</c>, an empty or white-space value is a parse error, so that an unset shell variable cannot select the
/// working directory, and a relative path resolves against the working directory. SharedKernel.Android.Tool compiles this file too.
/// </summary>
internal sealed class DirectoryOption : Option<string?>
{
    private readonly string _workingDirectory;

    /// <summary>Creates the option.</summary>
    public DirectoryOption(string name, string workingDirectory)
        : base(name)
    {
        _workingDirectory = workingDirectory;
        HelpName = "path";
        CustomParser = Parse;
    }

    private string? Parse(ArgumentResult result)
    {
        var path = result.Tokens is [.., var token] ? token.Value : string.Empty;
        if (string.IsNullOrWhiteSpace(path))
        {
            result.AddError($"{Name} requires a directory path.");
            return null;
        }

        if (path.Contains('\0', StringComparison.Ordinal))
        {
            result.AddError($"{Name} path contains a null character.");
            return null;
        }

        return Path.GetFullPath(path, _workingDirectory);
    }
}
