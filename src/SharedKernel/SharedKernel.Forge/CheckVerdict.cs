using System.Globalization;
using System.IO.Enumeration;
using System.Text.RegularExpressions;

namespace SharedKernel.Forge;

/// <summary>Turns the statuses of a commit into one <see cref="CheckState"/>, and tells a failure that is no verdict about the commit from one that is.</summary>
internal static partial class CheckVerdict
{
    /// <summary>
    /// Combines the checks that count. With required patterns only the matching checks count, and a pattern that no check
    /// matches is pending; without them every check counts. A failure wins over a pending check.
    /// </summary>
    public static CheckState Combine(IReadOnlyList<CommitCheck> checks, IReadOnlyList<string> required)
    {
        var counted = Counted(checks, required).ToArray();
        if (counted.Any(IsFailure))
        {
            return CheckState.Failure;
        }

        var missing = required.Any(pattern => !checks.Any(check => Matches(pattern, check)));
        if (missing || counted.Any(static check => check.State is not ("success" or "skipped")))
        {
            return CheckState.Pending;
        }

        return counted.Length == 0 ? CheckState.None : CheckState.Success;
    }

    /// <summary>
    /// Judges a failure by the jobs of the run that reported it. A run that finished with every job green contradicts the
    /// status; a run that is still going or was killed is cancelled; a run with a failed job is a failure. When the run cannot
    /// be read, the jobs of the commit decide: all cancelled is cancelled, anything else stays a failure.
    /// </summary>
    public static CheckState JudgeFailure(IReadOnlyList<CommitCheck> checks, IReadOnlyList<string> required, string sha, IReadOnlyList<ActionTask> tasks)
    {
        var target = Counted(checks, required).FirstOrDefault(static check => IsFailure(check) && check.TargetAddress is not null)?.TargetAddress;
        if (RunNumber(target) is { } number && tasks.Where(task => task.RunNumber == number).ToArray() is { Length: > 0 } jobs)
        {
            return jobs.Any(static job => job.Status == "failure") ? CheckState.Failure
                : jobs.All(static job => job.Status == "success") ? CheckState.Contradicted
                : CheckState.Cancelled;
        }

        var mine = tasks.Where(task => task.HeadSha == sha).ToArray();
        return mine.Length > 0 && mine.All(static task => task.Status == "cancelled") ? CheckState.Cancelled : CheckState.Failure;
    }

    /// <summary>Reads the run number from the address of a run, such as <c>/owner/name/actions/runs/1333/jobs/0</c>.</summary>
    public static long? RunNumber(string? targetAddress) =>
        targetAddress is not null
        && RunAddress().Match(targetAddress) is { Success: true } match
        && long.TryParse(match.Groups[1].ValueSpan, NumberStyles.None, CultureInfo.InvariantCulture, out var number)
            ? number
            : null;

    private static IEnumerable<CommitCheck> Counted(IReadOnlyList<CommitCheck> checks, IReadOnlyList<string> required) =>
        required.Count == 0 ? checks : checks.Where(check => required.Any(pattern => Matches(pattern, check)));

    private static bool IsFailure(CommitCheck check) => check.State is "failure" or "error";

    private static bool Matches(string pattern, CommitCheck check) => FileSystemName.MatchesSimpleExpression(pattern, check.Context, ignoreCase: false);

    [GeneratedRegex(@"/actions/runs/([0-9]{1,18})", RegexOptions.CultureInvariant | RegexOptions.NonBacktracking)]
    private static partial Regex RunAddress();
}
