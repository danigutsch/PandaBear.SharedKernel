using System.Globalization;
using System.Net;
using System.Text.Json;

namespace SharedKernel.Repositories.GitHub;

/// <summary>Reads what GitHub answers about the check runs and the statuses of a commit.</summary>
internal static class GitHubChecks
{
    private const int ChecksPerPage = 100;
    private const int MaxCheckPages = 10;

    /// <summary>Reads the check runs and the statuses of a commit.</summary>
    /// <exception cref="InvalidOperationException">GitHub refuses a request or returns an invalid answer, or there are more check runs than are read.</exception>
    public static async Task<CommitChecks> Read(GitHubRepositoryApi api, string repository, string commit, CancellationToken cancellationToken)
    {
        ForgeMerges.CheckCommit(commit, nameof(commit));
        var checks = new List<(string Name, bool? Passed)>();
        var pending = new List<string>();
        for (var page = 1; ; page++)
        {
            if (page > MaxCheckPages)
            {
                throw new InvalidOperationException($"{GitHubPullRequestStore.Operation}: commit {commit} of {repository} has more than {MaxCheckPages * ChecksPerPage} check runs.");
            }

            var path = string.Create(CultureInfo.InvariantCulture, $"commits/{commit}/check-runs?filter=latest&per_page={ChecksPerPage}&page={page}");
            var answer = await api.Send(api.Request(HttpMethod.Get, path, HttpStatusCode.OK), cancellationToken).ConfigureAwait(false);
            var (total, read) = GitHubPullRequestStore.Read(answer.Content, root => AddRuns(root, checks, pending));
            if (read == 0 || checks.Count + pending.Count >= total)
            {
                break;
            }
        }

        var statusPath = string.Create(CultureInfo.InvariantCulture, $"commits/{commit}/status?per_page={ChecksPerPage}");
        var combined = await api.Send(api.Request(HttpMethod.Get, statusPath, HttpStatusCode.OK), cancellationToken).ConfigureAwait(false);
        GitHubPullRequestStore.Read(combined.Content, root => AddStatuses(root, checks, pending));
        return ForgeMerges.Combine(checks, pending);
    }

    /// <summary>Adds the check runs of one page, and returns how many runs the commit has and how many the page had.</summary>
    private static (int Total, int Read) AddRuns(JsonElement root, List<(string Name, bool? Passed)> checks, List<string> pending)
    {
        var runs = root.GetProperty("check_runs");
        foreach (var run in runs.EnumerateArray())
        {
            AddRun(run, checks, pending);
        }

        return (root.GetProperty("total_count").GetInt32(), runs.GetArrayLength());
    }

    /// <summary>Adds the commit statuses.</summary>
    private static int AddStatuses(JsonElement root, List<(string Name, bool? Passed)> checks, List<string> pending)
    {
        foreach (var status in root.GetProperty("statuses").EnumerateArray())
        {
            var name = status.GetProperty("context").GetString() ?? "";
            switch (status.GetProperty("state").GetString())
            {
                case "success":
                    checks.Add((name, true));
                    break;
                case "pending":
                    pending.Add(name);
                    break;
                default:
                    checks.Add((name, false));
                    break;
            }
        }

        return 0;
    }

    private static void AddRun(JsonElement run, List<(string Name, bool? Passed)> checks, List<string> pending)
    {
        var name = run.GetProperty("name").GetString() ?? "";
        if (run.GetProperty("status").GetString() != "completed")
        {
            pending.Add(name);
            return;
        }

        checks.Add((name, run.GetProperty("conclusion").GetString() switch
        {
            "success" => true,
            "neutral" or "skipped" => null,
            _ => false,
        }));
    }
}
