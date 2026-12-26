using System.Text.RegularExpressions;
using SharedKernel.InputNormalization;
using YamlDotNet.RepresentationModel;

namespace SharedKernel.CI;

/// <summary>The pin rules that <see cref="WorkflowPins"/> applies to one workflow file or action file.</summary>
internal static partial class WorkflowPinRules
{
    private const string DockerScheme = "docker://";

    /// <summary>Reads <paramref name="file"/> and reports each job image and action reference in it that is not pinned.</summary>
    /// <param name="document">The file under check, which receives the problems.</param>
    /// <param name="file">The absolute path of the file.</param>
    /// <param name="action">Whether the file is an action file and not a workflow file.</param>
    /// <param name="ct">Cancels the read.</param>
    public static async Task VerifyFile(WorkflowPinDocument document, string file, bool action, CancellationToken ct)
    {
        if (await document.Load(file, action, ct).ConfigureAwait(false) is not { } top)
        {
            return;
        }

        if (action)
        {
            VerifyActionFile(document, top);
        }
        else
        {
            VerifyWorkflow(document, top);
        }
    }

    private static void VerifyWorkflow(WorkflowPinDocument document, YamlMappingNode top)
    {
        if (document.Field(top, "jobs") is not { Value: YamlMappingNode jobs })
        {
            document.Report(1, "The workflow has no jobs mapping, so no pin was checked.");
            return;
        }

        document.RefuseMergeKey(jobs);
        var forgejo = WorkflowPins.IsForge(document.Path);
        foreach (var (key, value) in jobs.Children)
        {
            if (value is not YamlMappingNode job)
            {
                document.Report(key, "The job is not a mapping, so no pin was checked.");
                continue;
            }

            document.RefuseMergeKey(job);
            if (document.GitHub is null)
            {
                VerifyImages(document, job);
            }

            if (forgejo || document.GitHub is not null)
            {
                if (document.Field(job, "uses") is { } reusable)
                {
                    VerifyAction(document, reusable.Value, owner: null, earlier: null);
                }

                VerifySteps(document, job);
            }
        }
    }

    private static void VerifyActionFile(WorkflowPinDocument document, YamlMappingNode top)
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
            else if (!value.StartsWith(DockerScheme, StringComparison.Ordinal) || !WorkflowPins.IsLiteralImage(value[DockerScheme.Length..]))
            {
                document.Report(image.Value, $"'{ControlCharacters.Escape(value)}' is not {DockerScheme} followed by the literal {WorkflowPins.ImageForm}.");
            }
        }

        VerifySteps(document, runs);
    }

    private static void VerifyImages(WorkflowPinDocument document, YamlMappingNode job)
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

    private static void VerifyImage(WorkflowPinDocument document, YamlScalarNode image, YamlMappingNode job)
    {
        var value = image.Value ?? string.Empty;
        if (WorkflowPins.IsLiteralImage(value))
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
            document.Report(image, $"'{ControlCharacters.Escape(value)}' takes the image from an expression. Write the literal {WorkflowPins.ImageForm}, or a matrix value whose listed values are such literals.");
        }
        else
        {
            document.ReportImage(image);
        }
    }

    // Returns false when an entry of the matrix does not supply the named value as a scalar; a scalar that is no literal image is reported at its own line.
    private static bool VerifyMatrix(WorkflowPinDocument document, YamlMappingNode job, string[] path)
    {
        if (document.Field(job, "strategy") is not { Value: YamlMappingNode strategy }
            || document.Field(strategy, "matrix") is not { Value: YamlMappingNode matrix }
            || path[0] is "include" or "exclude")
        {
            return false;
        }

        document.RefuseMergeKey(strategy);
        document.RefuseMergeKey(matrix);
        if (MatrixEntries(document, matrix, path[0]) is not { Count: > 0 } entries)
        {
            return false;
        }

        foreach (var entry in entries)
        {
            if (MatrixScalar(document, entry, path) is not { } scalar)
            {
                return false;
            }

            if (!WorkflowPins.IsLiteralImage(scalar.Value ?? string.Empty))
            {
                document.ReportImage(scalar);
            }
        }

        return true;
    }

    // Lists what each entry of the matrix supplies under the name, or nothing when an entry supplies no value.
    private static List<YamlNode>? MatrixEntries(WorkflowPinDocument document, YamlMappingNode matrix, string name)
    {
        List<YamlNode> entries = [];
        if (document.Field(matrix, name) is { } listed)
        {
            if (listed.Value is not YamlSequenceNode values)
            {
                return null;
            }

            entries.AddRange(values.Children);
        }

        if (document.Field(matrix, "include") is not { } include)
        {
            return entries;
        }

        if (include.Value is not YamlSequenceNode combinations || combinations.Children.Any(static combination => combination is not YamlMappingNode))
        {
            return null;
        }

        foreach (var combination in combinations.Children.Cast<YamlMappingNode>())
        {
            document.RefuseMergeKey(combination);
            if (document.Field(combination, name) is not { } added)
            {
                // WHY: An entry that matches no listed combination adds one, and that job would start without an image.
                return null;
            }

            entries.Add(added.Value);
        }

        return entries;
    }

    private static YamlScalarNode? MatrixScalar(WorkflowPinDocument document, YamlNode entry, string[] path)
    {
        var node = entry;
        foreach (var name in path.AsSpan(1))
        {
            if (node is not YamlMappingNode mapping)
            {
                return null;
            }

            document.RefuseMergeKey(mapping);
            node = document.Field(mapping, name)?.Value;
        }

        return node as YamlScalarNode;
    }

    private static void VerifySteps(WorkflowPinDocument document, YamlMappingNode owner)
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

        var all = sequence.Children.Cast<YamlMappingNode>().ToList();
        for (var index = 0; index < all.Count; index++)
        {
            document.RefuseMergeKey(all[index]);
            if (document.Field(all[index], "uses") is { } action)
            {
                VerifyAction(document, action.Value, all[index], all[..index]);
            }
        }
    }

    /// <summary>Checks the reference of the step <paramref name="owner"/> that follows <paramref name="earlier"/>, or of a job when both are <see langword="null"/>.</summary>
    private static void VerifyAction(WorkflowPinDocument document, YamlNode action, YamlMappingNode? owner, List<YamlMappingNode>? earlier)
    {
        if (document.GitHub is { } rule)
        {
            rule.Verify(document, action, owner, earlier);
            return;
        }

        var step = owner is not null;
        var value = (action as YamlScalarNode)?.Value ?? string.Empty;
        if (value.StartsWith("./", StringComparison.Ordinal))
        {
            // WHY: A local reference runs a file of the checkout, so it must be a file whose pins this check verified:
            // for a step the action file of the named directory, for a job the named workflow file.
            var target = value[2..];
            var known = step
                ? WorkflowPins.ForgeDirectories.Any(forge => target.StartsWith(forge + "actions/", StringComparison.Ordinal))
                    && (document.Read.Contains(target + "/action.yml") || document.Read.Contains(target + "/action.yaml"))
                : WorkflowPins.ForgeDirectories.Any(forge => target.StartsWith(forge + "workflows/", StringComparison.Ordinal)) && document.Read.Contains(target);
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

    [GeneratedRegex(@"\A\$\{\{\s*matrix\.(?<path>[A-Za-z_][A-Za-z0-9_-]*(?:\.[A-Za-z_][A-Za-z0-9_-]*)*)\s*\}\}\z", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex MatrixValue();

    [GeneratedRegex(@"\Ahttps://[a-z0-9][a-z0-9.-]*(?::[0-9]{1,5})?(?:/[A-Za-z0-9_-][A-Za-z0-9_.-]*){2,}@[0-9a-f]{40}\z", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex PinnedAction();

    [GeneratedRegex(@"\A['""]?\s+#\s*\S", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex ReleaseComment();
}
