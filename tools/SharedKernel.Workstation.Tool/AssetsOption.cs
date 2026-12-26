using System.CommandLine;
using System.CommandLine.Parsing;
using SharedKernel.IO;

namespace SharedKernel.Workstation.Tool;

/// <summary>The <c>--assets</c> option: the directory of the sources, which defaults to the repository root.</summary>
internal sealed class AssetsOption : Option<string>
{
    private readonly string _workingDirectory;

    /// <summary>Creates the option.</summary>
    /// <param name="workingDirectory">The absolute directory that a relative path resolves from.</param>
    public AssetsOption(string workingDirectory)
        : base("--assets")
    {
        _workingDirectory = workingDirectory;
        Description = "Directory that the sources are below. Defaults to the repository root.";
        HelpName = "path";
        CustomParser = Parse;
    }

    /// <summary>Returns the directory with the links in its own path resolved, so that only links below it are refused.</summary>
    /// <exception cref="IOException">The directory cannot be resolved.</exception>
    public string GetDirectory(StepRequest request) => FilePaths.ResolveLinks(request.ParseResult.GetValue(this) ?? request.Root);

    private string? Parse(ArgumentResult result)
    {
        var path = result.Tokens is [.., var token] ? token.Value : string.Empty;
        if (!string.IsNullOrWhiteSpace(path) && !path.Contains('\0', StringComparison.Ordinal))
        {
            return Path.GetFullPath(path, _workingDirectory);
        }

        result.AddError("--assets requires a directory path.");
        return null;
    }
}
