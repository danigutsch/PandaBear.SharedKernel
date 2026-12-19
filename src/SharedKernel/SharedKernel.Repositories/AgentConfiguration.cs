using SharedKernel.IO;

namespace SharedKernel.Repositories;

/// <summary>What a repository tells coding agents about itself in <c>.config/sharedkernel-agents.json</c>.</summary>
/// <param name="Version">The version of the format, which is 1.</param>
/// <param name="Image">The container image that commands run in, pinned by digest.</param>
/// <param name="Setup">The commands that prepare a checkout, such as restoring packages. Each is a program and its arguments, which no shell interprets.</param>
/// <param name="Test">The command that runs the tests.</param>
/// <param name="TestPaths">The directories and files that hold tests.</param>
/// <param name="Checks">The checks beside the tests.</param>
public sealed record AgentConfiguration(
    int Version,
    string Image,
    IReadOnlyList<IReadOnlyList<string>> Setup,
    IReadOnlyList<string> Test,
    IReadOnlyList<string> TestPaths,
    IReadOnlyList<AgentCheck> Checks)
{
    /// <summary>Returns whether a file holds tests: it is one of <see cref="TestPaths"/> or is below one.</summary>
    /// <param name="path">The path relative to the repository root, with <c>/</c> separators and case as Git stores it.</param>
    /// <returns><see langword="true"/> for a test file.</returns>
    /// <exception cref="ArgumentException">
    /// <paramref name="path"/> is absolute, has an empty, <c>.</c> or <c>..</c> segment, or has a <c>\</c> or <c>:</c>. There is no safe
    /// answer for it: one answer allows a change while tests are written, and the other one afterwards.
    /// </exception>
    public bool IsTestPath(string path)
    {
        if (!RepositoryPath.IsValid(path))
        {
            throw new ArgumentException("The path must be relative to the repository root, with '/' separators and without empty, '.', or '..' segments.", nameof(path));
        }

        return TestPaths.Any(testPath => path.StartsWith(testPath, StringComparison.Ordinal) && (path.Length == testPath.Length || path[testPath.Length] == '/'));
    }
}
