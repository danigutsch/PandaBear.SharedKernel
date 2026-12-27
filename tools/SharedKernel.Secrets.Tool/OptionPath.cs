using System.CommandLine.Parsing;

namespace SharedKernel.Secrets.Tool;

/// <summary>
/// Reads the value of an option that names a path. Like <c>--root</c>, an empty or white-space value is a parse error, so that an unset shell variable cannot
/// select the working directory. SharedKernel.Android.Tool compiles this file too.
/// </summary>
internal static class OptionPath
{
    /// <summary>Returns the path, or adds an error and returns <see langword="null"/>.</summary>
    /// <param name="result">Receives the error.</param>
    /// <param name="option">The name of the option.</param>
    /// <param name="path">The value.</param>
    /// <param name="kind">What the path names: a file or a directory.</param>
    /// <param name="workingDirectory">Where a relative path starts, or <see langword="null"/> to keep the path as it was given.</param>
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
}
