using SharedKernel.CI;
using SharedKernel.Repositories;

namespace SharedKernel.RepoConfig.Tool;

/// <summary>Runs the action pin check of the files under <c>.github</c> for <c>verify-action-pins</c>.</summary>
internal static class ActionPinCheck
{
    /// <summary>The manifest path relative to the repository root.</summary>
    public const string DefaultManifestPath = GitHubActionPins.DefaultManifestPath;

    /// <summary>Returns one issue for each action reference or Docker action image that is not pinned, with its line.</summary>
    /// <exception cref="InvalidOperationException">The manifest is missing or invalid, or the root has no <c>.github/workflows</c> directory.</exception>
    public static async Task<VerificationIssue[]> Run(string rootPath, string? manifestPath, CancellationToken ct)
    {
        var problems = await GitHubActionPins.Verify(rootPath, manifestPath, ct).ConfigureAwait(false);
        return [.. problems.Select(static problem => new VerificationIssue(problem.Path, $"Line {problem.Line}: {problem.Message}"))];
    }
}
