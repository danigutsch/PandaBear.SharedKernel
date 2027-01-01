using System.CommandLine;
using SharedKernel.CommandLine;
using SharedKernel.InputNormalization;

namespace SharedKernel.Packages.Tool;

/// <summary>
/// The <c>--home</c> option: the directory that installed targets are relative to. An empty value is a parse error, so an
/// unset shell variable cannot select another directory, and a relative path resolves against the working directory.
/// </summary>
internal sealed class HomeOption : DirectoryOption
{
    private readonly string? _defaultDirectory;

    /// <summary>Creates the option.</summary>
    /// <param name="workingDirectory">The absolute directory that a relative value resolves from.</param>
    /// <param name="defaultDirectory">The directory without the option, or <see langword="null"/> when it is unknown. A relative path or a file-system root counts as unknown.</param>
    public HomeOption(string workingDirectory, string? defaultDirectory)
        : base("--home", workingDirectory)
    {
        _defaultDirectory = defaultDirectory;
        Description = "Directory that the targets are relative to. Defaults to the user profile directory.";
    }

    /// <summary>Returns the absolute home directory.</summary>
    /// <exception cref="InvalidOperationException">The option is absent and the user profile directory is unknown.</exception>
    /// <exception cref="DirectoryNotFoundException">The home directory does not exist.</exception>
    public string GetExistingDirectory(ParseResult parseResult)
    {
        var directory = parseResult.GetValue(this) ?? DefaultDirectory();
        return Directory.Exists(directory)
            ? directory
            : throw new DirectoryNotFoundException("--home is not an existing directory: " + ControlCharacters.Escape(directory));
    }

    private string DefaultDirectory() =>
        Path.IsPathFullyQualified(_defaultDirectory ?? string.Empty) && _defaultDirectory != Path.GetPathRoot(_defaultDirectory)
            ? _defaultDirectory!
            : throw new InvalidOperationException("The user profile directory is unknown. Pass --home <path>.");
}
