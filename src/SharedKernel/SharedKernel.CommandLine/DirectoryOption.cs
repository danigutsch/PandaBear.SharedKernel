using System.CommandLine;

namespace SharedKernel.CommandLine;

/// <summary>
/// An option that names a directory, which need not exist. An empty or white-space value is a parse error, so that an unset
/// shell variable cannot select the working directory.
/// </summary>
public class DirectoryOption : Option<string>
{
    /// <summary>Creates the option.</summary>
    /// <param name="name">The option name, such as <c>--assets</c>.</param>
    /// <param name="workingDirectory">The absolute directory that a relative path resolves from, or <see langword="null"/> to keep the path as it was given.</param>
    /// <exception cref="ArgumentException"><paramref name="name"/> is empty or has white space, or <paramref name="workingDirectory"/> is a relative path.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> is <see langword="null"/>.</exception>
    public DirectoryOption(string name, string? workingDirectory)
        : base(name)
    {
        var directory = OptionPath.WorkingDirectory(workingDirectory);
        HelpName = "path";
        CustomParser = result => OptionPath.Read(result, Name, "directory", directory);
    }
}
