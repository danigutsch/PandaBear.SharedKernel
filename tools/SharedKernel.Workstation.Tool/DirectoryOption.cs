using System.CommandLine;
using System.CommandLine.Parsing;

namespace SharedKernel.Workstation.Tool;

/// <summary>An option that names a directory. An empty value is a parse error, so that an unset shell variable cannot select another one.</summary>
internal sealed class DirectoryOption : Option<string>
{
    private readonly string _workingDirectory;

    /// <summary>Creates the option.</summary>
    /// <param name="name">The name with its dashes.</param>
    /// <param name="description">The help text, which names the default.</param>
    /// <param name="workingDirectory">The absolute directory that a relative path resolves from.</param>
    public DirectoryOption(string name, string description, string workingDirectory)
        : base(name)
    {
        _workingDirectory = workingDirectory;
        Description = description;
        HelpName = "path";
        CustomParser = Parse;
    }

    private string? Parse(ArgumentResult result)
    {
        var path = result.Tokens is [.., var token] ? token.Value : string.Empty;
        if (!string.IsNullOrWhiteSpace(path) && !path.Contains('\0', StringComparison.Ordinal))
        {
            return Path.GetFullPath(path, _workingDirectory);
        }

        result.AddError($"{Name} requires a directory path.");
        return null;
    }
}
