using System.Text.Json;
using System.Text.RegularExpressions;

namespace SharedKernel.CI;

/// <summary>
/// Writes the manifest of a CI run: the workflow, the run and attempt, the commit that was checked, and the result of each job
/// that the final gate depends on. A later job or a merge check reads it to see which commit a run covered and how it ended.
/// </summary>
public static partial class CiRunManifest
{
    /// <summary>The job results that GitHub Actions and Forgejo Actions report in <c>needs.&lt;job&gt;.result</c>.</summary>
    private static readonly string[] JobResults = ["success", "failure", "cancelled", "skipped"];

    /// <summary>Parses the <c>build_required</c> output of the change selection, which is absent when the selection job failed.</summary>
    /// <param name="value">The output text.</param>
    /// <returns><see langword="true"/> or <see langword="false"/> for <c>true</c> or <c>false</c>, and <see langword="null"/> for anything else.</returns>
    public static bool? ParseBuildRequired(string? value) => value switch
    {
        "true" => true,
        "false" => false,
        _ => null,
    };

    /// <summary>Writes the manifest, replacing the file and creating its directory.</summary>
    /// <param name="path">The manifest file.</param>
    /// <param name="workflow">The workflow name.</param>
    /// <param name="runId">The run identifier.</param>
    /// <param name="runAttempt">The attempt of the run, starting at 1.</param>
    /// <param name="eventName">The event that started the run.</param>
    /// <param name="checkedCommit">The commit the run checked out.</param>
    /// <param name="pullRequestHead">The head commit of the pull request, or <see langword="null"/> or empty for another event.</param>
    /// <param name="buildRequired">Whether the selection required a build; <see langword="null"/> when it is unknown.</param>
    /// <param name="jobResults">The job name and result pairs, each result <c>success</c>, <c>failure</c>, <c>cancelled</c> or <c>skipped</c>.</param>
    /// <param name="ct">Cancels the write.</param>
    /// <exception cref="ArgumentNullException">A required argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The attempt is below 1, or a text argument is blank.</exception>
    /// <exception cref="InvalidDataException">A job name is unsafe, a result is unknown, or there is no job.</exception>
    public static async Task Write(
        string path,
        string workflow,
        string runId,
        int runAttempt,
        string eventName,
        string checkedCommit,
        string? pullRequestHead,
        bool? buildRequired,
        IReadOnlyList<KeyValuePair<string, string>> jobResults,
        CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentException.ThrowIfNullOrWhiteSpace(workflow);
        ArgumentException.ThrowIfNullOrWhiteSpace(runId);
        ArgumentException.ThrowIfNullOrWhiteSpace(eventName);
        ArgumentException.ThrowIfNullOrWhiteSpace(checkedCommit);
        ArgumentNullException.ThrowIfNull(jobResults);
        ArgumentOutOfRangeException.ThrowIfLessThan(runAttempt, 1);
        if (jobResults.Count == 0)
        {
            throw new InvalidDataException("A manifest lists at least one job.");
        }

        foreach (var (name, result) in jobResults)
        {
            if (!JobName().IsMatch(name))
            {
                throw new InvalidDataException("A job name starts with a lowercase letter or digit and uses only lowercase letters, digits and '-'.");
            }

            if (!JobResults.Contains(result, StringComparer.Ordinal))
            {
                throw new InvalidDataException($"The result of job '{name}' must be success, failure, cancelled or skipped.");
            }
        }

        if (jobResults.Select(static job => job.Key).Distinct(StringComparer.Ordinal).Count() != jobResults.Count)
        {
            throw new InvalidDataException("A manifest lists each job once.");
        }

        using var stream = new MemoryStream();
        var writer = new Utf8JsonWriter(stream, new JsonWriterOptions { Indented = true });
        await using (writer.ConfigureAwait(false))
        {
            writer.WriteStartObject();
            writer.WriteNumber("schemaVersion", 1);
            writer.WriteString("workflow", workflow);
            writer.WriteString("runId", runId);
            writer.WriteNumber("runAttempt", runAttempt);
            writer.WriteString("event", eventName);
            writer.WriteString("checkedCommit", checkedCommit);
            if (string.IsNullOrEmpty(pullRequestHead))
            {
                writer.WriteNull("pullRequestHead");
            }
            else
            {
                writer.WriteString("pullRequestHead", pullRequestHead);
            }

            if (buildRequired is { } required)
            {
                writer.WriteBoolean("buildRequired", required);
            }
            else
            {
                writer.WriteNull("buildRequired");
            }

            writer.WriteStartObject("jobResults");
            foreach (var (name, result) in jobResults)
            {
                writer.WriteString(name, result);
            }

            writer.WriteEndObject();
            writer.WriteEndObject();
        }

        var directory = Path.GetDirectoryName(Path.GetFullPath(path));
        if (directory is not null)
        {
            _ = Directory.CreateDirectory(directory);
        }

        await File.WriteAllBytesAsync(path, stream.ToArray(), ct).ConfigureAwait(false);
    }

    [GeneratedRegex(@"\A[a-z0-9][a-z0-9-]*\z", RegexOptions.CultureInvariant)]
    private static partial Regex JobName();
}
