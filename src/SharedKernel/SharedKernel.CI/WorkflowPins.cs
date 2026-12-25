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
    private const string ForgejoActions = ".forgejo/actions";
    private const string Forgejo = ".forgejo/";
    private const string MergeKey = "<<";
    private const int MaxBytes = 1024 * 1024;
    private const int MaxDepth = 64;
    private const int MaxEvents = 100_000;

    /// <summary>
    /// Checks <c>.github/workflows</c>, <c>.forgejo/workflows</c>, the composite actions under <c>.forgejo/actions</c> and
    /// <paramref name="workflows"/> when it names another directory.
    /// </summary>
    /// <param name="root">The absolute root of the checkout.</param>
    /// <param name="workflows">A further workflow directory relative to <paramref name="root"/>, or <see langword="null"/>.</param>
    /// <param name="ct">Cancels the check.</param>
    /// <returns>The number of files read and one line for each problem.</returns>
    /// <exception cref="ArgumentException"><paramref name="root"/> is blank.</exception>
    /// <exception cref="InvalidOperationException">The root has none of the workflow directories, or <paramref name="workflows"/> is not a repository-relative path.</exception>
    public static async Task<WorkflowPinResult> Verify(string root, string? workflows, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(root);
        root = Path.GetFullPath(root);
        string[] directories = [.. new[] { GitHubWorkflows, ForgejoWorkflows, workflows?.Replace('\\', '/').TrimEnd('/') }
            .OfType<string>()
            .Distinct(StringComparer.Ordinal)
            .Where(directory => Directory.Exists(RepositoryPath.Parse(directory).ResolveUnder(root)))];
        if (directories.Length == 0)
        {
            throw new InvalidOperationException($"The root has no {GitHubWorkflows} or {ForgejoWorkflows} directory, so no pin was checked.");
        }

        List<string> problems = [];
        var files = 0;
        foreach (var directory in directories)
        {
            foreach (var file in Directory.EnumerateFiles(RepositoryPath.Parse(directory).ResolveUnder(root)).Where(IsYaml).Order(StringComparer.Ordinal))
            {
                files++;
                await VerifyFile(root, file, action: false, problems, ct).ConfigureAwait(false);
            }
        }

        var actions = RepositoryPath.Parse(ForgejoActions).ResolveUnder(root);
        if (Directory.Exists(actions))
        {
            var options = new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = FileAttributes.ReparsePoint, IgnoreInaccessible = false };
            foreach (var file in Directory.EnumerateFiles(actions, "*", options).Where(static file => Path.GetFileName(file) is "action.yml" or "action.yaml").Order(StringComparer.Ordinal))
            {
                files++;
                await VerifyFile(root, file, action: true, problems, ct).ConfigureAwait(false);
            }
        }

        return new WorkflowPinResult(files, [.. problems.Distinct(StringComparer.Ordinal)]);
    }

    private static bool IsYaml(string path) => Path.GetExtension(path) is ".yml" or ".yaml";

    private static async Task VerifyFile(string root, string file, bool action, List<string> problems, CancellationToken ct)
    {
        var relative = Path.GetRelativePath(root, file).Replace(Path.DirectorySeparatorChar, '/');
        var document = new Document(relative, problems);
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
        YamlStream yaml = [];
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
                        document.Report(1, $"The file nests deeper than {MaxDepth} levels or holds more than {MaxEvents} YAML events.");
                        return;
                    }
                }
            }

            using var reader = new StringReader(text);
            yaml.Load(reader);
        }
        catch (YamlException exception)
        {
            document.Report((int)exception.Start.Line, "The file is not valid YAML: " + ControlCharacters.Escape(exception.Message));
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
            if (Field(top, "runs") is { Value: YamlMappingNode runs })
            {
                document.RefuseMergeKey(runs);
                VerifySteps(document, runs);
            }

            return;
        }

        if (Field(top, "jobs") is not { Value: YamlMappingNode jobs })
        {
            document.Report(1, "The workflow has no jobs mapping, so no pin was checked.");
            return;
        }

        document.RefuseMergeKey(jobs);
        var forgejo = relative.StartsWith(Forgejo, StringComparison.Ordinal);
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
                if (Field(job, "uses") is { } reusable)
                {
                    VerifyAction(document, reusable.Value);
                }

                VerifySteps(document, job);
            }
        }
    }

    private static void VerifyImages(Document document, YamlMappingNode job)
    {
        if (Field(job, "container") is { } container)
        {
            var image = container.Value;
            if (image is YamlMappingNode specification)
            {
                document.RefuseMergeKey(specification);
                image = Field(specification, "image")?.Value;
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

        if (Field(job, "services") is not { } services)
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
            if (Field((YamlMappingNode)service, "image") is { Value: YamlScalarNode scalar })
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
        if (Field(job, "strategy") is not { Value: YamlMappingNode strategy }
            || Field(strategy, "matrix") is not { Value: YamlMappingNode matrix }
            || path[0] is "include" or "exclude")
        {
            return false;
        }

        document.RefuseMergeKey(strategy);
        document.RefuseMergeKey(matrix);
        List<YamlNode> entries = [];
        if (Field(matrix, path[0]) is { } listed)
        {
            if (listed.Value is not YamlSequenceNode values)
            {
                return false;
            }

            entries.AddRange(values.Children);
        }

        if (Field(matrix, "include") is { } include)
        {
            if (include.Value is not YamlSequenceNode combinations || combinations.Children.Any(static combination => combination is not YamlMappingNode))
            {
                return false;
            }

            foreach (var combination in combinations.Children.Cast<YamlMappingNode>())
            {
                document.RefuseMergeKey(combination);
                if (Field(combination, path[0]) is { } added)
                {
                    entries.Add(added.Value);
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
                node = Field(mapping, name)?.Value;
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
        if (Field(owner, "steps") is not { } steps)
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
            if (Field(step, "uses") is { } action)
            {
                VerifyAction(document, action.Value);
            }
        }
    }

    private static void VerifyAction(Document document, YamlNode action)
    {
        var value = (action as YamlScalarNode)?.Value ?? string.Empty;
        if (value.StartsWith("./", StringComparison.Ordinal))
        {
            return;
        }

        if (!PinnedAction().IsMatch(value))
        {
            document.Report(action, $"'{ControlCharacters.Escape(value)}' is not an absolute https URL of an action pinned to a full 40-character commit.");
            return;
        }

        var line = document.Lines[(int)action.End.Line - 1];
        if (!ReleaseComment().IsMatch(line.AsSpan(Math.Min(line.Length, Math.Max(0, (int)action.End.Column - 1)))))
        {
            document.Report(action, $"'{value}' needs its release as a trailing comment, such as '# v4'.");
        }
    }

    /// <summary>Finds a key that is written out in <paramref name="mapping"/>; a merge key is refused where the mapping is first read.</summary>
    private static (YamlNode Key, YamlNode Value)? Field(YamlMappingNode mapping, string name)
    {
        foreach (var (key, value) in mapping.Children)
        {
            if (key is YamlScalarNode scalar && string.Equals(scalar.Value, name, StringComparison.Ordinal))
            {
                return (key, value);
            }
        }

        return null;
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

    [GeneratedRegex(@"\s#\s*\S", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex ReleaseComment();

    /// <summary>One file under check: its path for the problem lines, its text lines for trailing comments, and the shared problem list.</summary>
    private sealed class Document(string path, List<string> problems)
    {
        public string[] Lines { get; set; } = [];

        public void Report(YamlNode node, string message) => Report((int)node.Start.Line, message);

        public void Report(int line, string message) => problems.Add($"{path}:{line}: {message}");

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
