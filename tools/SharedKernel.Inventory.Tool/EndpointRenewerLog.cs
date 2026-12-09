namespace SharedKernel.Inventory.Tool;

/// <summary>
/// The declared recent log of a certificate renewer, and the lines that prove it made a decision or is failing. A renewal job that crash-loops is
/// indistinguishable from a healthy one from the outside, and the certificate on disk keeps working until it expires.
/// </summary>
/// <param name="File">The repository-relative file that holds the log.</param>
/// <param name="Decisions">Lower-case fragments of a line that shows the renewer reached a decision: issued, renewed or not needed.</param>
/// <param name="Errors">Lower-case fragments of a line that shows the renewer never got as far as a decision.</param>
internal sealed record EndpointRenewerLog(string File, IReadOnlyList<string> Decisions, IReadOnlyList<string> Errors)
{
    /// <summary>The number of lines at the end of the log that are judged, enough for a half-day sleep and a crash loop's noise.</summary>
    internal const int Tail = 200;

    /// <summary>Gets the fragments of the renewer that the declaration was written for.</summary>
    internal static IReadOnlyList<string> DefaultDecisions { get; } = ["server responded with a certificate", ": no renewal.", "renewal is not needed"];

    /// <summary>Gets the fragments of a renewer that crash-loops with a shell error.</summary>
    internal static IReadOnlyList<string> DefaultErrors { get; } = ["not found", "permission denied", "no such file"];

    /// <summary>
    /// Judges a log. Position matters: an error line that the loop has since recovered from is not a failure, and a decision line that predates
    /// the breakage is not a pass.
    /// </summary>
    /// <param name="log">The log text.</param>
    internal SmokeVerdict Judge(string log)
    {
        var lines = log.Split('\n').Select(static line => line.TrimEnd('\r')).Where(static line => line.Trim().Length > 0).TakeLast(Tail).ToArray();
        if (lines.Length == 0)
        {
            return SmokeVerdict.Fail("the renewer log is EMPTY: the renewal loop has produced nothing, so it has never renewed");
        }

        var decision = Last(lines, Decisions);
        var error = Last(lines, Errors);
        if (error > decision)
        {
            return SmokeVerdict.Fail($"the renewal loop is failing, not renewing: '{SmokeText.Excerpt(lines[error])}'");
        }

        return decision < 0
            ? SmokeVerdict.Fail($"no renewer decision in the last {Tail} log lines: nothing proves renewal ever runs; last line '{SmokeText.Excerpt(lines[^1])}'")
            : SmokeVerdict.Pass($"renewal loop alive: {SmokeText.Excerpt(lines[decision])}");
    }

    private static int Last(string[] lines, IReadOnlyList<string> needles)
        => Array.FindLastIndex(lines, line => needles.Any(needle => line.Contains(needle, StringComparison.OrdinalIgnoreCase)));
}
