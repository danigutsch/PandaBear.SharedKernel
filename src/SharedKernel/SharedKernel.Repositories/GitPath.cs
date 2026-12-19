namespace SharedKernel.Repositories;

/// <summary>Checks the names of files. .NET and the output of Git show bytes that are not valid UTF-8 as a replacement character, which names another file or none.</summary>
internal static class GitPath
{
    private const char Replacement = '\uFFFD';

    /// <summary>Returns whether a name is the real one.</summary>
    /// <param name="path">The name or path.</param>
    /// <returns>Whether it has no replaced bytes.</returns>
    internal static bool IsValid(ReadOnlySpan<char> path) => !path.Contains(Replacement);

    /// <summary>Refuses a name that is not the real one.</summary>
    /// <param name="path">The name or path.</param>
    /// <returns>The path.</returns>
    /// <exception cref="InvalidOperationException">The name is not valid UTF-8.</exception>
    internal static string Require(string path) =>
        IsValid(path) ? path : throw new InvalidOperationException($"The name of a file is not valid UTF-8: {path}");
}
