using System.Globalization;
using static SharedKernel.RepoConfig.Tool.ResourceBudgetProcess;

namespace SharedKernel.RepoConfig.Tool.Tests.Component;

/// <summary>Supplies a single fabricated procfs stat entry to the process observation seam.</summary>
internal static class ResourceBudgetProcStatFixture
{
    /// <summary>Formats a Linux stat line whose command name contains a space and a closing parenthesis.</summary>
    /// <param name="id">The process id.</param>
    /// <param name="state">The one-letter process state.</param>
    /// <param name="start">The start time in clock ticks after boot.</param>
    /// <returns>The stat line.</returns>
    internal static string Stat(int id, string state, ulong start) => string.Create(
        CultureInfo.InvariantCulture, $"{id} (s) h) {state} {string.Join(' ', Enumerable.Repeat('0', 18))} {start} 0 0\n");

    /// <summary>Answers only the stat entry of the given process and rejects any other procfs read.</summary>
    /// <param name="id">The process whose stat entry is fabricated.</param>
    /// <param name="contents">The stat contents, or <see langword="null"/> when the entry is unavailable.</param>
    /// <param name="readable">Whether the read established the contents or the absence.</param>
    /// <returns>The procfs reader.</returns>
    internal static ProcReader Reader(int id, string? contents, bool readable)
    {
        var expected = FormattableString.Invariant($"/proc/{id}/stat");
        return (string file, out bool established) =>
        {
            file.ShouldBe(expected, "An exited or unreadable root must not be walked.");
            established = readable;
            return contents;
        };
    }
}
