using SharedKernel.IO;

namespace SharedKernel.CI;

/// <summary>
/// Verifies every action that the workflows and action files under <c>.github</c> use: an external reference pins the
/// full commit SHA that the action pin manifest approves and repeats the approved version as its trailing comment, a
/// local reference names a file that the check read, and a Docker action names a literal image. It reads files only.
/// </summary>
public static class GitHubActionPins
{
    /// <summary>The manifest path relative to the repository root.</summary>
    public const string DefaultManifestPath = ".github/action-pins.json";

    private const string Workflows = ".github/workflows";
    private const string Actions = ".github/actions";

    /// <summary>
    /// Checks the files directly in <c>.github/workflows</c> and every <c>action.yml</c> or <c>action.yaml</c> under
    /// <c>.github/actions</c>. A <c>docker://</c> step reference is never approved. A local step reference must name an
    /// action directory under <c>.github/actions</c> that was read, or lie below a directory that the manifest lists in
    /// <c>checkoutPaths</c> and that the last earlier <c>actions/checkout</c> step of the same job that touches it names
    /// as its <c>path</c>, with no <c>continue-on-error</c> and no condition or the same one; the repository and revision of that checkout are not checked. A local job reference must name a
    /// workflow file that was read.
    /// The image of a Docker action must be <c>docker://</c> followed by <see cref="WorkflowPins.ImageForm"/>.
    /// </summary>
    /// <param name="root">The root of the checkout.</param>
    /// <param name="manifestPath">The manifest, relative to <paramref name="root"/> or absolute, or <see langword="null"/> for <see cref="DefaultManifestPath"/>.</param>
    /// <param name="ct">Cancels the check.</param>
    /// <returns>One entry for each problem, ordered by file.</returns>
    /// <exception cref="ArgumentException"><paramref name="root"/> is blank.</exception>
    /// <exception cref="InvalidOperationException">
    /// The manifest is missing, unreadable, too large, or invalid, or the root has no <c>.github/workflows</c> directory.
    /// </exception>
    public static async Task<IReadOnlyList<WorkflowPinProblem>> Verify(string root, string? manifestPath, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(root);
        root = Path.GetFullPath(root);
        GitHubActionRule rule = new(await ActionPinManifest.Read(Path.GetFullPath(manifestPath ?? DefaultManifestPath, root), ct).ConfigureAwait(false));
        var directory = RepositoryPath.Parse(Workflows).ResolveUnder(root);
        if (!Directory.Exists(directory))
        {
            throw new InvalidOperationException($"The root has no {Workflows} directory, so no action pin was checked.");
        }

        List<WorkflowPinProblem> problems = [];
        List<string> workflows = [];
        List<string> actions = [];
        WorkflowPins.Collect(root, directory, recurse: false, WorkflowPins.IsYaml, workflows, problems);
        if (RepositoryPath.Parse(Actions).ResolveUnder(root) is var composite && Directory.Exists(composite))
        {
            WorkflowPins.Collect(root, composite, recurse: true, WorkflowPins.IsActionFile, actions, problems);
        }

        var read = workflows.Concat(actions).Select(file => WorkflowPins.Relative(root, file)).ToHashSet(StringComparer.Ordinal);
        foreach (var (file, action) in workflows.Select(static file => (file, false)).Concat(actions.Select(static file => (file, true))))
        {
            WorkflowPinDocument document = new(WorkflowPins.Relative(root, file), read, problems) { GitHub = rule };
            await WorkflowPinRules.VerifyFile(document, file, action, ct).ConfigureAwait(false);
        }

        return [.. problems.DistinctBy(static problem => problem.ToString(), StringComparer.Ordinal).OrderBy(static problem => problem.Path, StringComparer.Ordinal).ThenBy(static problem => problem.Line)];
    }
}
