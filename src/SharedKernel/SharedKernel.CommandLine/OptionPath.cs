using System.CommandLine.Parsing;

namespace SharedKernel.CommandLine;

/// <summary>
/// Reads the value of an option that names a path. An empty or white-space value is a parse error, so that an unset shell
/// variable cannot select the working directory, and so is a null character, which a response file can supply.
/// </summary>
internal static class OptionPath
{
    /// <summary>Returns the path of the last token, or adds an error and returns <see langword="null"/>.</summary>
    /// <param name="result">Holds the tokens and receives the error.</param>
    /// <param name="option">The name of the option.</param>
    /// <param name="kind">What the path names: a file or a directory.</param>
    /// <param name="workingDirectory">Where a relative path starts, or <see langword="null"/> to keep the path as it was given.</param>
    public static string? Read(ArgumentResult result, string option, string kind, string? workingDirectory) =>
        Read(result, option, result.Tokens is [.., var token] ? token.Value : string.Empty, kind, workingDirectory);

    /// <summary>Returns <paramref name="path"/>, or adds an error and returns <see langword="null"/>.</summary>
    public static string? Read(ArgumentResult result, string option, string path, string kind, string? workingDirectory)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            result.AddError($"{option} requires a {kind} path.");
            return null;
        }

        if (path.Contains('\0', StringComparison.Ordinal))
        {
            result.AddError($"{option} path contains a null character.");
            return null;
        }

        return workingDirectory is null ? path : Path.GetFullPath(path, workingDirectory);
    }

    /// <summary>Returns the working directory in its full form when it is absolute or <see langword="null"/>.</summary>
    /// <exception cref="ArgumentException"><paramref name="workingDirectory"/> is a relative path.</exception>
    public static string? WorkingDirectory(string? workingDirectory)
    {
        if (workingDirectory is null)
        {
            return null;
        }

        return Path.IsPathFullyQualified(workingDirectory)
            ? Path.GetFullPath(workingDirectory)
            : throw new ArgumentException("The working directory must be an absolute path.", nameof(workingDirectory));
    }
}
