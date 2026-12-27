using System.CommandLine;

namespace SharedKernel.Secrets.Tool;

/// <summary>An option that names a file. An empty or white-space value is a parse error. SharedKernel.Android.Tool compiles this file too.</summary>
internal sealed class FileOption : Option<string?>
{
    /// <summary>Creates the option.</summary>
    /// <param name="name">The name.</param>
    /// <param name="workingDirectory">Where a relative path starts, or <see langword="null"/> to keep the path as it was given.</param>
    public FileOption(string name, string? workingDirectory)
        : base(name)
    {
        HelpName = "path";
        CustomParser = result => result.Tokens is [.., { Value: "-" }] && AcceptsStandardInput
            ? "-"
            : OptionPath.Read(result, Name, result.Tokens is [.., var token] ? token.Value : string.Empty, "file", workingDirectory);
    }

    /// <summary>Gets a value indicating whether <c>-</c> means standard input instead of a file of that name.</summary>
    public bool AcceptsStandardInput { get; init; }
}
