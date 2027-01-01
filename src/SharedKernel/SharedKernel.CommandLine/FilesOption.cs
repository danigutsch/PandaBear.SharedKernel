using System.CommandLine;

namespace SharedKernel.CommandLine;

/// <summary>An option that names one file each time it is given. Each value follows the rules of <see cref="FileOption"/>.</summary>
public sealed class FilesOption : Option<string[]>
{
    /// <summary>Creates the option.</summary>
    /// <param name="name">The option name, such as <c>--exclude</c>.</param>
    /// <param name="workingDirectory">The absolute directory that a relative path resolves from, or <see langword="null"/> to keep the path as it was given.</param>
    /// <exception cref="ArgumentException"><paramref name="name"/> is empty or has white space, or <paramref name="workingDirectory"/> is a relative path.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> is <see langword="null"/>.</exception>
    public FilesOption(string name, string? workingDirectory)
        : base(name)
    {
        var directory = OptionPath.WorkingDirectory(workingDirectory);
        HelpName = "path";
        AllowMultipleArgumentsPerToken = false;
        CustomParser = result => [.. result.Tokens.Select(token => OptionPath.Read(result, Name, token.Value, "file", directory)).OfType<string>()];
    }
}
