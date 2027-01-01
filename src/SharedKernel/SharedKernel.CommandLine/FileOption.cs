using System.CommandLine;

namespace SharedKernel.CommandLine;

/// <summary>
/// An option that names a file, which need not exist. An empty or white-space value is a parse error, so that an unset shell
/// variable cannot select the working directory.
/// </summary>
public sealed class FileOption : Option<string>
{
    private const string StandardInput = "-";

    /// <summary>Creates the option.</summary>
    /// <param name="name">The option name, such as <c>--identity</c>.</param>
    /// <param name="workingDirectory">The absolute directory that a relative path resolves from, or <see langword="null"/> to keep the path as it was given.</param>
    /// <exception cref="ArgumentException"><paramref name="name"/> is empty or has white space, or <paramref name="workingDirectory"/> is a relative path.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> is <see langword="null"/>.</exception>
    public FileOption(string name, string? workingDirectory)
        : base(name)
    {
        var directory = OptionPath.WorkingDirectory(workingDirectory);
        HelpName = "path";
        CustomParser = result => AcceptsStandardInput && result.Tokens is [.., { Value: StandardInput }]
            ? StandardInput
            : OptionPath.Read(result, Name, "file", directory);
    }

    /// <summary>Gets a value indicating whether <c>-</c> means standard input and stays as it is, instead of a file of that name.</summary>
    public bool AcceptsStandardInput { get; init; }
}
