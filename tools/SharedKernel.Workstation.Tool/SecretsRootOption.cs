using System.CommandLine;
using SharedKernel.CommandLine;
using SharedKernel.IO;

namespace SharedKernel.Workstation.Tool;

/// <summary>The option that names the root of the encrypted files and of the rules for their recipients.</summary>
internal sealed class SecretsRootOption : DirectoryOption
{
    /// <summary>Creates the option.</summary>
    /// <param name="workingDirectory">The absolute directory that a relative path resolves from.</param>
    public SecretsRootOption(string workingDirectory)
        : base("--secrets-root", workingDirectory)
    {
        Description = "Root directory of the encrypted files and of .config/sharedkernel-secrets.json. Defaults to the repository root.";
    }

    /// <summary>Returns the root of the encrypted files with its links resolved.</summary>
    /// <param name="parseResult">The parsed command line.</param>
    /// <param name="repository">The root of the repository, with its links resolved, which applies without the option.</param>
    public string Resolve(ParseResult parseResult, string repository) =>
        parseResult.GetValue(this) is { } selected ? FilePaths.ResolveLinks(selected) : repository;
}
