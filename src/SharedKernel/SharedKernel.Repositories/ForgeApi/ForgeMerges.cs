using System.Text;
using System.Text.Json;

namespace SharedKernel.Repositories;

/// <summary>What the pull request stores of the forges share for checks and merges.</summary>
internal static class ForgeMerges
{
    private const int MaxReason = 300;

    /// <summary>Checks that a text is a full commit hash, so that it is safe in an address.</summary>
    /// <exception cref="ArgumentException">The text is not a hash of 40 or 64 hex digits.</exception>
    public static void CheckCommit(string commit, string parameter)
    {
        ArgumentNullException.ThrowIfNull(commit);
        if (commit.Length is not (40 or 64) || !commit.All(static digit => char.IsAsciiHexDigit(digit)))
        {
            throw new ArgumentException("A commit is named by its full hash of 40 or 64 hex digits.", parameter);
        }
    }

    /// <summary>Puts the results of single checks together.</summary>
    /// <param name="checks">The name of each check, and whether it passed (<see langword="true"/>), failed (<see langword="false"/>), or says nothing (<see langword="null"/>, such as skipped).</param>
    /// <param name="pending">The names of the checks that have not finished.</param>
    public static CommitChecks Combine(IReadOnlyList<(string Name, bool? Passed)> checks, IReadOnlyList<string> pending)
    {
        string[] failed = [.. checks.Where(static check => check.Passed is false).Select(static check => check.Name)];
        string[] notPassed = [.. failed, .. pending];
        var total = checks.Count + pending.Count;
        var state = failed.Length > 0 ? CommitCheckState.Failed
            : pending.Count > 0 ? CommitCheckState.Pending
            : checks.Any(static check => check.Passed is true) ? CommitCheckState.Passed
            : CommitCheckState.None;
        return new CommitChecks(state, total, notPassed);
    }

    /// <summary>Returns the message of an answer that refuses, shortened and on one line, or a text for an answer without one.</summary>
    public static string Reason(byte[] content)
    {
        try
        {
            using var document = JsonDocument.Parse(content);
            if (document.RootElement.ValueKind is JsonValueKind.Object
                && document.RootElement.TryGetProperty("message", out var message)
                && message.ValueKind is JsonValueKind.String
                && message.GetString() is { Length: > 0 } text)
            {
                var line = new StringBuilder(text.Length);
                foreach (var character in text)
                {
                    line.Append(char.IsControl(character) ? ' ' : character);
                }

                return line.Length > MaxReason ? line.ToString(0, MaxReason) : line.ToString();
            }
        }
        catch (JsonException)
        {
            // WHY: An answer that is not JSON has no message to show, and the outcome is known from the status code.
        }

        return "The forge gave no reason.";
    }
}
