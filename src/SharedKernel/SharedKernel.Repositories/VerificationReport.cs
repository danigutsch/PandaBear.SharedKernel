using SharedKernel.InputNormalization;

namespace SharedKernel.Repositories;

/// <summary>Writes the result of a repository check.</summary>
public static class VerificationReport
{
    /// <summary>Writes that a check found nothing, or its issues, and returns the exit code.</summary>
    /// <param name="issues">The issues that the check found.</param>
    /// <param name="passed">The message when there are none.</param>
    /// <param name="heading">The line before the issues.</param>
    /// <param name="output">Receives the message.</param>
    /// <param name="error">Receives the heading and the issues.</param>
    /// <param name="ct">Cancels the write.</param>
    /// <returns>Zero without issues, and otherwise one.</returns>
    /// <exception cref="ArgumentNullException">A required argument is <see langword="null"/>.</exception>
    public static async Task<int> Write(
        IReadOnlyCollection<VerificationIssue> issues, string passed, string heading, TextWriter output, TextWriter error, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(issues);
        ArgumentNullException.ThrowIfNull(passed);
        ArgumentNullException.ThrowIfNull(heading);
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(error);
        if (issues.Count == 0)
        {
            await output.WriteLineAsync(passed.AsMemory(), ct).ConfigureAwait(false);
            return 0;
        }

        await error.WriteLineAsync(heading.AsMemory(), ct).ConfigureAwait(false);
        foreach (var issue in issues)
        {
            await error.WriteLineAsync($"- {ControlCharacters.Escape(issue.Path)}: {ControlCharacters.Escape(issue.Message)}".AsMemory(), ct).ConfigureAwait(false);
        }

        return 1;
    }
}
