using SharedKernel.CommandLine;
using SharedKernel.IO;

namespace SharedKernel.Workstation.Tool;

/// <summary>The root of the encrypted files, for the commands that decrypt declared documents.</summary>
internal static class SecretsRoot
{
    /// <summary>Creates the option that names the root of the encrypted files and of the rules for their recipients.</summary>
    /// <param name="workingDirectory">The absolute directory that a relative path resolves from.</param>
    public static DirectoryOption Option(string workingDirectory) => new("--secrets-root", workingDirectory)
    {
        Description = "Root directory of the encrypted files and of .config/sharedkernel-secrets.json. Defaults to the repository root.",
    };

    /// <summary>Returns the root of the encrypted files with its links resolved.</summary>
    /// <param name="selected">The value of <see cref="Option"/>, or <see langword="null"/> without the option.</param>
    /// <param name="repository">The root of the repository, with its links resolved.</param>
    public static string Resolve(string? selected, string repository) => selected is null ? repository : FilePaths.ResolveLinks(selected);
}
