using System.Text.RegularExpressions;
using SharedKernel.InputNormalization;
using SharedKernel.IO;

namespace SharedKernel.CI;

/// <summary>
/// Verifies that every job image in the workflow files of a checkout is a literal with registry, name, tag and SHA-256
/// digest, and that every action a Forgejo workflow uses is an absolute URL pinned to a full commit with its release as
/// a trailing comment. It reads files only: no process starts and nothing is fetched.
/// </summary>
public static partial class WorkflowPins
{
    /// <summary>The only accepted form of a job image.</summary>
    public const string ImageForm = "<registry>/<name>:<tag>@sha256:<64 hex>";

    private const string GitHubWorkflows = ".github/workflows";
    private const string ForgejoWorkflows = ".forgejo/workflows";

    /// <summary>The directories that Forgejo reads workflows from, in subdirectories too, and that hold local actions.</summary>
    internal static readonly string[] ForgeDirectories = [".forgejo/", ".gitea/"];

    /// <summary>
    /// Checks <c>.github/workflows</c>, the <c>workflows</c> directories of <c>.forgejo</c> and <c>.gitea</c> with their
    /// subdirectories, every action under the <c>actions</c> directories of both, and <paramref name="workflows"/> when
    /// it names another directory.
    /// </summary>
    /// <param name="root">The absolute root of the checkout.</param>
    /// <param name="workflows">A further workflow directory relative to <paramref name="root"/>, or <see langword="null"/>.</param>
    /// <param name="ct">Cancels the check.</param>
    /// <returns>The number of files read and one line for each problem.</returns>
    /// <exception cref="ArgumentException"><paramref name="root"/> is blank.</exception>
    /// <exception cref="InvalidOperationException">
    /// The root has no workflow directory or no workflow file, or <paramref name="workflows"/> is not an existing
    /// repository-relative directory.
    /// </exception>
    public static async Task<WorkflowPinResult> Verify(string root, string? workflows, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(root);
        root = Path.GetFullPath(root);
        List<WorkflowPinProblem> problems = [];
        var (found, actions) = Files(root, workflows, problems);
        var read = found.Concat(actions).Select(file => Relative(root, file)).ToHashSet(StringComparer.Ordinal);
        foreach (var file in found)
        {
            await WorkflowPinRules.VerifyFile(new WorkflowPinDocument(Relative(root, file), read, problems), file, action: false, ct).ConfigureAwait(false);
        }

        foreach (var file in actions)
        {
            await WorkflowPinRules.VerifyFile(new WorkflowPinDocument(Relative(root, file), read, problems), file, action: true, ct).ConfigureAwait(false);
        }

        return new WorkflowPinResult(found.Count + actions.Count, [.. problems.Select(static problem => problem.ToString()).Distinct(StringComparer.Ordinal)]);
    }

    /// <summary>
    /// Lists the workflow files and the action files that <see cref="Verify"/> reads under the absolute
    /// <paramref name="root"/>, each as an absolute path, and adds one line to <paramref name="problems"/> for each linked directory.
    /// </summary>
    /// <exception cref="InvalidOperationException">
    /// The root has no workflow directory or no workflow file, or <paramref name="workflows"/> is not an existing
    /// repository-relative directory.
    /// </exception>
    internal static (List<string> Workflows, List<string> Actions) Files(string root, string? workflows, List<WorkflowPinProblem> problems)
    {
        workflows = workflows?.Replace('\\', '/').TrimEnd('/');
        if (workflows is not null && !Directory.Exists(RepositoryPath.Parse(workflows).ResolveUnder(root)))
        {
            throw new InvalidOperationException("--workflows is not an existing directory: " + ControlCharacters.Escape(workflows));
        }

        string?[] candidates = [GitHubWorkflows, .. ForgeDirectories.Select(static forge => forge + "workflows"), workflows];
        string[] directories = [.. candidates
            .OfType<string>()
            .Distinct(StringComparer.Ordinal)
            .Where(directory => Directory.Exists(RepositoryPath.Parse(directory).ResolveUnder(root)))];
        if (directories.Length == 0)
        {
            throw new InvalidOperationException($"The root has no {GitHubWorkflows} or {ForgejoWorkflows} directory, so no pin was checked.");
        }

        List<string> found = [];
        foreach (var directory in directories)
        {
            var before = found.Count;
            Collect(root, RepositoryPath.Parse(directory).ResolveUnder(root), IsForge(directory + "/"), IsYaml, found, problems);
            if (found.Count == before && string.Equals(directory, workflows, StringComparison.Ordinal))
            {
                throw new InvalidOperationException("--workflows holds no workflow file: " + ControlCharacters.Escape(directory));
            }
        }

        if (found.Count == 0)
        {
            throw new InvalidOperationException("The workflow directories hold no workflow file, so no pin was checked.");
        }

        List<string> actions = [];
        foreach (var directory in ForgeDirectories.Select(forge => RepositoryPath.Parse(forge + "actions").ResolveUnder(root)).Where(Directory.Exists))
        {
            Collect(root, directory, recurse: true, IsActionFile, actions, problems);
        }

        return (found, actions);
    }

    /// <summary>Checks whether the file name has a YAML extension.</summary>
    internal static bool IsYaml(string path) =>
        Path.GetExtension(path) is var extension && (extension.Equals(".yml", StringComparison.OrdinalIgnoreCase) || extension.Equals(".yaml", StringComparison.OrdinalIgnoreCase));

    /// <summary>Checks whether the file name is that of an action file.</summary>
    internal static bool IsActionFile(string name) =>
        name.Equals("action.yml", StringComparison.OrdinalIgnoreCase) || name.Equals("action.yaml", StringComparison.OrdinalIgnoreCase);

    /// <summary>Checks whether the root-relative path is under a directory that Forgejo reads.</summary>
    internal static bool IsForge(string relative) => ForgeDirectories.Any(forge => relative.StartsWith(forge, StringComparison.Ordinal));

    /// <summary>Returns <paramref name="path"/> relative to <paramref name="root"/> with <c>/</c> between its segments.</summary>
    internal static string Relative(string root, string path) => Path.GetRelativePath(root, path).Replace(Path.DirectorySeparatorChar, '/');

    /// <summary>
    /// Lists the wanted files of <paramref name="directory"/> in name order. A linked directory is reported and not
    /// entered; a linked file is listed and refused when it is read.
    /// </summary>
    internal static void Collect(string root, string directory, bool recurse, Func<string, bool> wanted, List<string> files, List<WorkflowPinProblem> problems)
    {
        foreach (var entry in new DirectoryInfo(directory).EnumerateFileSystemInfos().OrderBy(static entry => entry.Name, StringComparer.Ordinal))
        {
            if (entry is not DirectoryInfo)
            {
                if (wanted(entry.Name))
                {
                    files.Add(entry.FullName);
                }
            }
            else if (recurse && entry.LinkTarget is not null)
            {
                problems.Add(new WorkflowPinProblem(ControlCharacters.Escape(Relative(root, entry.FullName)), 1, "The directory is a link, so it cannot be checked."));
            }
            else if (recurse)
            {
                Collect(root, entry.FullName, recurse, wanted, files, problems);
            }
        }
    }

    /// <summary>Checks whether <paramref name="value"/> is a job image with registry, name, tag and SHA-256 digest.</summary>
    /// <param name="value">The image reference as a workflow file writes it.</param>
    /// <exception cref="ArgumentNullException"><paramref name="value"/> is <see langword="null"/>.</exception>
    public static bool IsLiteralImage(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        return LiteralImage().IsMatch(value);
    }

    // A registry is a host with a dot, a host with a port, or localhost, so a Docker Hub short name is no registry.
    [GeneratedRegex(
        @"\A(?:[a-z0-9][a-z0-9-]*(?:\.[a-z0-9][a-z0-9-]*)+(?::[0-9]{1,5})?|[a-z0-9][a-z0-9-]*:[0-9]{1,5}|localhost)(?:/[a-z0-9][a-z0-9._-]*)+:[A-Za-z0-9_][A-Za-z0-9._-]{0,127}@sha256:[0-9a-f]{64}\z",
        RegexOptions.CultureInvariant,
        matchTimeoutMilliseconds: 1000)]
    private static partial Regex LiteralImage();
}
