using System.Text;
using System.Text.RegularExpressions;
using SharedKernel.InputNormalization;
using SharedKernel.IO;
using YamlDotNet.Core;
using YamlDotNet.RepresentationModel;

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
    private const string DockerScheme = "docker://";

    // Forgejo reads workflows from .forgejo and from .gitea, in subdirectories too, and both hold local actions.
    private static readonly string[] ForgeDirectories = [".forgejo/", ".gitea/"];
    private const string MergeKey = "<<";
    private const int MaxBytes = 1024 * 1024;
    private const int MaxDepth = 64;
    private const int MaxEvents = 100_000;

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
        List<string> problems = [];
        var (found, actions) = Files(root, workflows, problems);
        var read = found.Concat(actions).Select(file => Relative(root, file)).ToHashSet(StringComparer.Ordinal);
        foreach (var file in found)
        {
            await VerifyFile(root, file, action: false, read, problems, ct).ConfigureAwait(false);
        }

        foreach (var file in actions)
        {
            await VerifyFile(root, file, action: true, read, problems, ct).ConfigureAwait(false);
        }

        return new WorkflowPinResult(found.Count + actions.Count, [.. problems.Distinct(StringComparer.Ordinal)]);
    }

    /// <summary>
    /// Lists the workflow files and the action files that <see cref="Verify"/> reads under the absolute
    /// <paramref name="root"/>, each as an absolute path, and adds one line to <paramref name="problems"/> for each linked directory.
    /// </summary>
    /// <exception cref="InvalidOperationException">
    /// The root has no workflow directory or no workflow file, or <paramref name="workflows"/> is not an existing
    /// repository-relative directory.
    /// </exception>
    internal static (List<string> Workflows, List<string> Actions) Files(string root, string? workflows, List<string> problems)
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
            Collect(root, RepositoryPath.Parse(directory).ResolveUnder(root), IsForge(directory + "/"), static name => IsYaml(name), found, problems);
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
            Collect(root, directory, recurse: true, static name => name.Equals("action.yml", StringComparison.OrdinalIgnoreCase) || name.Equals("action.yaml", StringComparison.OrdinalIgnoreCase), actions, problems);
        }

        return (found, actions);
    }

    private static bool IsYaml(string path) =>
        Path.GetExtension(path) is var extension && (extension.Equals(".yml", StringComparison.OrdinalIgnoreCase) || extension.Equals(".yaml", StringComparison.OrdinalIgnoreCase));

    private static bool IsForge(string relative) => ForgeDirectories.Any(forge => relative.StartsWith(forge, StringComparison.Ordinal));

    /// <summary>Returns <paramref name="path"/> relative to <paramref name="root"/> with <c>/</c> between its segments.</summary>
    internal static string Relative(string root, string path) => Path.GetRelativePath(root, path).Replace(Path.DirectorySeparatorChar, '/');

    // Lists the wanted files in name order. A linked directory is reported and not entered; a linked file is listed and refused when it is read.
    private static void Collect(string root, string directory, bool recurse, Func<string, bool> wanted, List<string> files, List<string> problems)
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
                problems.Add($"{ControlCharacters.Escape(Relative(root, entry.FullName))}:1: The directory is a link, so it cannot be checked.");
            }
            else if (recurse)
            {
                Collect(root, entry.FullName, recurse, wanted, files, problems);
            }
        }
    }

    private static async Task VerifyFile(string root, string file, bool action, HashSet<string> read, List<string> problems, CancellationToken ct)
    {
        var relative = Relative(root, file);
        var document = new Document(relative, read, problems);
        if (new FileInfo(file).LinkTarget is not null)
        {
            document.Report(1, "The file is a link, so it cannot be checked.");
            return;
        }

        if (await BoundedReader.ReadFile(file, MaxBytes, ct).ConfigureAwait(false) is not { } content)
        {
            document.Report(1, "The file exceeds the 1 MiB size limit.");
            return;
        }

        var text = Encoding.UTF8.GetString(content);
        if (OtherLineBreak().IsMatch(text))
        {
            document.Report(1, "The file has line breaks other than LF and CRLF, so its lines cannot be told apart.");
            return;
        }

        if (!TryLoad(text, out var yaml, out var line, out var problem))
        {
            document.Report(line, problem);
            return;
        }

        if (yaml.Documents is not [{ RootNode: YamlMappingNode top }])
        {
            document.Report(1, action ? "The action is not one YAML mapping, so no pin was checked." : "The workflow has no jobs mapping, so no pin was checked.");
            return;
        }

        document.Lines = text.Split('\n');
        document.RefuseMergeKey(top);
        if (action)
        {
            VerifyActionFile(document, top);
            return;
        }

        if (document.Field(top, "jobs") is not { Value: YamlMappingNode jobs })
        {
            document.Report(1, "The workflow has no jobs mapping, so no pin was checked.");
            return;
        }

        document.RefuseMergeKey(jobs);
        var forgejo = IsForge(relative);
        foreach (var (key, value) in jobs.Children)
        {
            if (value is not YamlMappingNode job)
            {
                document.Report(key, "The job is not a mapping, so no pin was checked.");
                continue;
            }

            document.RefuseMergeKey(job);
            VerifyImages(document, job);
            if (forgejo)
            {
                if (document.Field(job, "uses") is { } reusable)
                {
                    VerifyAction(document, reusable.Value, step: false);
                }

                VerifySteps(document, job);
            }
        }
    }

    /// <summary>
    /// Reads <paramref name="text"/> as YAML when it nests no deeper and holds no more events than the check allows.
    /// Otherwise <paramref name="line"/> and <paramref name="problem"/> say why it was not read.
    /// </summary>
    internal static bool TryLoad(string text, out YamlStream yaml, out int line, out string problem)
    {
        yaml = [];
        line = 1;
        problem = string.Empty;
        try
        {
            // WHY: The representation graph is built recursively, so nesting and size are bounded before it is built.
            using (var preflight = new StringReader(text))
            {
                var parser = new Parser(preflight);
                var depth = 0;
                var events = 0;
                while (parser.MoveNext())
                {
                    depth += parser.Current!.NestingIncrease;
                    if (depth > MaxDepth || ++events > MaxEvents)
                    {
                        problem = $"The file nests deeper than {MaxDepth} levels or holds more than {MaxEvents} YAML events.";
                        return false;
                    }
                }
            }

            using var reader = new StringReader(text);
            yaml.Load(reader);
            return true;
        }
        catch (YamlException exception)
        {
            line = (int)exception.Start.Line;
            problem = "The file is not valid YAML: " + ControlCharacters.Escape(exception.Message);
            return false;
        }
    }

    private static void VerifyActionFile(Document document, YamlMappingNode top)
    {
        if (document.Field(top, "runs") is not { Value: YamlMappingNode runs })
        {
            document.Report(1, "The action has no runs mapping, so no pin was checked.");
            return;
        }

        document.RefuseMergeKey(runs);
        if (document.Field(runs, "image") is not { } image)
        {
            if (document.Field(runs, "using") is { Value: YamlScalarNode { Value: { } kind } } declared && kind.Equals("docker", StringComparison.OrdinalIgnoreCase))
            {
                document.Report(declared.Key, "The action names no image.");
            }
        }
        else
        {
            // WHY: A Docker action runs in this image. A Dockerfile is refused, because its base image is not read here.
            if (image.Value is not YamlScalarNode { Value: { } value })
            {
                document.Report(image.Key, "The action names no image.");
            }
            else if (!value.StartsWith(DockerScheme, StringComparison.Ordinal) || !IsLiteralImage(value[DockerScheme.Length..]))
            {
                document.Report(image.Value, $"'{ControlCharacters.Escape(value)}' is not {DockerScheme} followed by the literal {ImageForm}.");
            }
        }

        VerifySteps(document, runs);
    }

    private static void VerifyImages(Document document, YamlMappingNode job)
    {
        if (document.Field(job, "container") is { } container)
        {
            var image = container.Value;
            if (image is YamlMappingNode specification)
            {
                document.RefuseMergeKey(specification);
                image = document.Field(specification, "image")?.Value;
            }

            if (image is YamlScalarNode scalar)
            {
                VerifyImage(document, scalar, job);
            }
            else
            {
                document.Report(container.Key, "The container names no image.");
            }
        }

        if (document.Field(job, "services") is not { } services)
        {
            return;
        }

        if (services.Value is not YamlMappingNode named || named.Children.Values.Any(static service => service is not YamlMappingNode))
        {
            document.Report(services.Key, "The services are not a mapping of mappings, so no pin was checked.");
            return;
        }

        document.RefuseMergeKey(named);
        foreach (var (name, service) in named.Children)
        {
            document.RefuseMergeKey((YamlMappingNode)service);
            if (document.Field((YamlMappingNode)service, "image") is { Value: YamlScalarNode scalar })
            {
                VerifyImage(document, scalar, job);
            }
            else
            {
                document.Report(name, "The service names no image.");
            }
        }
    }

    private static void VerifyImage(Document document, YamlScalarNode image, YamlMappingNode job)
    {
        var value = image.Value ?? string.Empty;
        if (IsLiteralImage(value))
        {
            return;
        }

        if (MatrixValue().Match(value) is { Success: true } match)
        {
            if (!VerifyMatrix(document, job, match.Groups["path"].Value.Split('.')))
            {
                document.Report(image, $"'{ControlCharacters.Escape(value)}' names a matrix value that the job's matrix does not list as a literal image in every entry.");
            }
        }
        else if (value.Contains("${{", StringComparison.Ordinal))
        {
            document.Report(image, $"'{ControlCharacters.Escape(value)}' takes the image from an expression. Write the literal {ImageForm}, or a matrix value whose listed values are such literals.");
        }
        else
        {
            document.ReportImage(image);
        }
    }

    // Returns false when an entry of the matrix does not supply the named value as a scalar; a scalar that is no literal image is reported at its own line.
    private static bool VerifyMatrix(Document document, YamlMappingNode job, string[] path)
    {
        if (document.Field(job, "strategy") is not { Value: YamlMappingNode strategy }
            || document.Field(strategy, "matrix") is not { Value: YamlMappingNode matrix }
            || path[0] is "include" or "exclude")
        {
            return false;
        }

        document.RefuseMergeKey(strategy);
        document.RefuseMergeKey(matrix);
        List<YamlNode> entries = [];
        var listed = document.Field(matrix, path[0]);
        if (listed is not null)
        {
            if (listed.Value.Value is not YamlSequenceNode values)
            {
                return false;
            }

            entries.AddRange(values.Children);
        }

        if (document.Field(matrix, "include") is { } include)
        {
            if (include.Value is not YamlSequenceNode combinations || combinations.Children.Any(static combination => combination is not YamlMappingNode))
            {
                return false;
            }

            foreach (var combination in combinations.Children.Cast<YamlMappingNode>())
            {
                document.RefuseMergeKey(combination);
                if (document.Field(combination, path[0]) is { } added)
                {
                    entries.Add(added.Value);
                }
                else
                {
                    // WHY: An entry that matches no listed combination adds one, and that job would start without an image.
                    return false;
                }
            }
        }

        if (entries.Count == 0)
        {
            return false;
        }

        foreach (var entry in entries)
        {
            var node = entry;
            foreach (var name in path.AsSpan(1))
            {
                if (node is not YamlMappingNode mapping)
                {
                    return false;
                }

                document.RefuseMergeKey(mapping);
                node = document.Field(mapping, name)?.Value;
            }

            if (node is not YamlScalarNode scalar)
            {
                return false;
            }

            if (!IsLiteralImage(scalar.Value ?? string.Empty))
            {
                document.ReportImage(scalar);
            }
        }

        return true;
    }

    private static void VerifySteps(Document document, YamlMappingNode owner)
    {
        if (document.Field(owner, "steps") is not { } steps)
        {
            return;
        }

        if (steps.Value is not YamlSequenceNode sequence || sequence.Children.Any(static step => step is not YamlMappingNode))
        {
            document.Report(steps.Key, "The steps are not a sequence of mappings, so no pin was checked.");
            return;
        }

        foreach (var step in sequence.Children.Cast<YamlMappingNode>())
        {
            document.RefuseMergeKey(step);
            if (document.Field(step, "uses") is { } action)
            {
                VerifyAction(document, action.Value, step: true);
            }
        }
    }

    private static void VerifyAction(Document document, YamlNode action, bool step)
    {
        var value = (action as YamlScalarNode)?.Value ?? string.Empty;
        if (value.StartsWith("./", StringComparison.Ordinal))
        {
            // WHY: A local reference runs a file of the checkout, so it must be a file whose pins this check verified:
            // for a step the action file of the named directory, for a job the named workflow file.
            var target = value[2..];
            var known = step
                ? ForgeDirectories.Any(forge => target.StartsWith(forge + "actions/", StringComparison.Ordinal))
                    && (document.Read.Contains(target + "/action.yml") || document.Read.Contains(target + "/action.yaml"))
                : ForgeDirectories.Any(forge => target.StartsWith(forge + "workflows/", StringComparison.Ordinal)) && document.Read.Contains(target);
            if (!known)
            {
                document.Report(action, $"'{ControlCharacters.Escape(value)}' is a local reference to no action or workflow file that this check read.");
            }

            return;
        }

        if (!PinnedAction().IsMatch(value))
        {
            document.Report(action, $"'{ControlCharacters.Escape(value)}' is not an absolute https URL of an action pinned to a full 40-character commit.");
            return;
        }

        // WHY: A block scalar ends on a later line, where a comment no longer belongs to the reference.
        var index = (int)action.End.Line - 1;
        var line = action.Start.Line == action.End.Line && index < document.Lines.Length ? document.Lines[index] : string.Empty;
        if (!ReleaseComment().IsMatch(line.AsSpan(Math.Min(line.Length, Math.Max(0, (int)action.End.Column - 1)))))
        {
            document.Report(action, $"'{value}' needs its release as a trailing comment, such as '# v4'.");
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

    [GeneratedRegex(@"\A\$\{\{\s*matrix\.(?<path>[A-Za-z_][A-Za-z0-9_-]*(?:\.[A-Za-z_][A-Za-z0-9_-]*)*)\s*\}\}\z", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex MatrixValue();

    [GeneratedRegex(@"\Ahttps://[a-z0-9][a-z0-9.-]*(?::[0-9]{1,5})?(?:/[A-Za-z0-9_-][A-Za-z0-9_.-]*){2,}@[0-9a-f]{40}\z", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex PinnedAction();

    // YAML also breaks lines at a lone CR, NEL, LS and PS; this check tells lines apart at LF only.
    [GeneratedRegex(@"\r(?!\n)|[\u0085\u2028\u2029]", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex OtherLineBreak();

    [GeneratedRegex(@"\A['""]?\s+#\s*\S", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex ReleaseComment();

    /// <summary>One file under check: its path for the problem lines, its text lines for trailing comments, and the shared problem list.</summary>
    private sealed class Document(string path, HashSet<string> read, List<string> problems)
    {
        /// <summary>Gets the root-relative paths of every file that the check reads.</summary>
        public HashSet<string> Read => read;

        public string[] Lines { get; set; } = [];

        public void Report(YamlNode node, string message) => Report((int)node.Start.Line, message);

        public void Report(int line, string message) => problems.Add($"{ControlCharacters.Escape(path)}:{line}: {message}");

        /// <summary>
        /// Finds a key that is written out in <paramref name="mapping"/>. A key that differs from <paramref name="name"/>
        /// only in case is reported, because a runner that ignores case would read a field this check does not.
        /// </summary>
        public (YamlNode Key, YamlNode Value)? Field(YamlMappingNode mapping, string name)
        {
            (YamlNode Key, YamlNode Value)? found = null;
            foreach (var (key, value) in mapping.Children)
            {
                if (key is not YamlScalarNode { Value: { } text } || !text.Equals(name, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                if (text.Equals(name, StringComparison.Ordinal))
                {
                    found = (key, value);
                }
                else
                {
                    Report(key, $"The key '{ControlCharacters.Escape(text)}' differs from '{name}' only in case, so it cannot be checked.");
                }
            }

            return found;
        }

        public void ReportImage(YamlScalarNode image) =>
            Report(image, $"'{ControlCharacters.Escape(image.Value ?? string.Empty)}' is not the literal {ImageForm}.");

        /// <summary>Reports a merge key, whose fields the representation graph does not apply and this check would not see.</summary>
        public void RefuseMergeKey(YamlMappingNode mapping)
        {
            if (Field(mapping, MergeKey) is { } merge)
            {
                Report(merge.Key, "A merge key supplies fields that cannot be checked; write them out.");
            }
        }
    }
}
