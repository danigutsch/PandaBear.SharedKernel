using SharedKernel.Repositories;
using SharedKernel.Repositories.GitHub;

namespace SharedKernel.RepoConfig.Tool;

/// <summary>Runs the test taxonomy verification of <c>verify-test-taxonomy</c> and writes its findings.</summary>
internal static class TestTaxonomyReport
{
    /// <summary>Checks the test taxonomy, with optional advisory reporting and the read-only GitHub Project check.</summary>
    public static async Task<int> Run(
        string rootPath, bool report, bool githubProject, HttpClient? httpClient, TextWriter output, TextWriter error, CancellationToken ct)
    {
        var issues = await TestTaxonomyVerifier.Verify(rootPath, ct).ConfigureAwait(false);
        if (issues.Count == 0)
        {
            await output.WriteLineAsync("Test taxonomy is valid.".AsMemory(), ct).ConfigureAwait(false);
        }
        else
        {
            RepoConfigToolApplication.WriteIssues(error, "Test taxonomy findings:", issues);
        }

        if (!githubProject)
        {
            return report || issues.Count == 0 ? 0 : 1;
        }

        using var connection = GitHubConnections.FromEnvironment(httpClient, "Project taxonomy verification");
        var projectIssues = await GitHubProjectTaxonomyVerifier.Verify(rootPath, connection, ct).ConfigureAwait(false);
        if (projectIssues.Count == 0)
        {
            await output.WriteLineAsync("GitHub Project taxonomy is valid.".AsMemory(), ct).ConfigureAwait(false);
        }
        else
        {
            RepoConfigToolApplication.WriteIssues(error, "GitHub Project taxonomy findings:", projectIssues);
        }

        return report || (issues.Count == 0 && projectIssues.Count == 0) ? 0 : 1;
    }
}
