using SharedKernel.IO;

namespace SharedKernel.AI.Repositories;

/// <summary>What a repository tells coding agents about itself in <c>.config/sharedkernel-agents.json</c>.</summary>
/// <param name="Version">The version of the format, which is 1 or 2. Only version 2 has the properties beside the constructor parameters.</param>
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
    /// <summary>Gets the IDs of the package ecosystems, as <see cref="RepositoryEcosystem.Id"/> has them. When empty, detect them with <see cref="RepositoryEcosystem.Detect"/>.</summary>
    public IReadOnlyList<string> Ecosystems { get; init; } = [];

    /// <summary>Gets the classes of files whose change needs more care, such as <c>auth</c>, each with the <see cref="RepositoryGlob"/> patterns of its files.</summary>
    public IReadOnlyDictionary<string, IReadOnlyList<string>> RiskPaths { get; init; } = new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal);

    /// <summary>Gets the scanners that run on a change.</summary>
    public IReadOnlyList<AgentScan> Scans { get; init; } = [];

    /// <summary>Gets the hosts beside the registries of the ecosystems that restoring packages needs. This is a request: whoever runs the agents decides whether to allow them.</summary>
    public IReadOnlyList<string> RestoreHosts { get; init; } = [];

    /// <summary>Gets what the repository says about skills.</summary>
    public AgentSkillSettings Skills { get; init; } = new([]);

    /// <summary>Returns the classes of <see cref="RiskPaths"/> that a file belongs to.</summary>
    /// <param name="path">The path relative to the repository root, with <c>/</c> separators.</param>
    /// <returns>The names of the classes, in ordinal order.</returns>
    /// <exception cref="ArgumentException">
    /// <paramref name="path"/> is absolute, has an empty, <c>.</c> or <c>..</c> segment, or has a <c>\</c> or <c>:</c>.
    /// </exception>
    public IReadOnlyList<string> RiskClasses(string path)
    {
        if (!RepositoryPath.IsValid(path))
        {
            throw new ArgumentException("The path must be relative to the repository root, with '/' separators and without empty, '.', or '..' segments.", nameof(path));
        }

        return [.. RiskPaths.Where(entry => entry.Value.Any(pattern => RepositoryGlob.IsMatch(pattern, path))).Select(static entry => entry.Key).Order(StringComparer.Ordinal)];
    }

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
