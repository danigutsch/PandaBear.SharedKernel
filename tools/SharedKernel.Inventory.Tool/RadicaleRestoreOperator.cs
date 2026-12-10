using System.CommandLine;
using System.Globalization;

namespace SharedKernel.Inventory.Tool;

/// <summary>
/// Asserts that a restored Radicale collections tree is a usable calendar: not empty, every expected collection present with readable properties, every item a whole object with a
/// UID, and the canary event that the configuration lane plants present. It reads files only, never follows a link and never reads more than a bounded size from one file. Exit
/// codes: 0 the restore is proven, 1 anything else, including a refused argument.
/// </summary>
internal static class RadicaleRestoreOperator
{
    /// <summary>Verifies one restored tree.</summary>
    /// <param name="io">Where the transcript goes.</param>
    /// <param name="root">The restored collection root.</param>
    /// <param name="canaryUid">The UID of the planted canary event.</param>
    /// <param name="expect">The collections that must be present, as relative paths with forward slashes.</param>
    /// <param name="linkNames">The file names of the links that the site declares, such as the link of the shared collection into every home.</param>
    /// <param name="ct">Cancels the run.</param>
    internal static async Task<int> Verify(InvocationConfiguration io, string root, string canaryUid, IReadOnlyList<string> expect, IReadOnlyList<string> linkNames, CancellationToken ct)
    {
        if (!Accepted(canaryUid, expect) || !linkNames.All(static name => Plain(name) && name.IndexOfAny(['/', '\\']) < 0 && name is not ("." or "..")))
        {
            await io.Error.WriteLineAsync("The canary UID and each expected collection must be nonempty text without control characters; a collection is a relative path of names separated by '/', and a link name is one file name.".AsMemory(), ct).ConfigureAwait(false);
            return 1;
        }

        var result = await RadicaleRestoreChecker.Check(root, canaryUid, expect, linkNames, ct).ConfigureAwait(false);
        foreach (var failure in result.Failures)
        {
            await io.Error.WriteLineAsync($"FAIL {Display(failure)}".AsMemory(), ct).ConfigureAwait(false);
        }

        if (result.Failures.Count > 0)
        {
            return 1;
        }

        var items = result.Items.ToString(CultureInfo.InvariantCulture);
        await io.Output.WriteLineAsync($"OK {result.Collections.Count.ToString(CultureInfo.InvariantCulture)} collection(s), {items} item(s), canary {Display(canaryUid)} present: {Display(string.Join(", ", result.Collections))}".AsMemory(), ct).ConfigureAwait(false);
        return 0;
    }

    private static bool Accepted(string canaryUid, IReadOnlyList<string> expect)
        => Plain(canaryUid) && expect.All(static name => Plain(name) && name[0] != '/' && !name.Contains('\\', StringComparison.Ordinal)
            && name.Split('/').All(static part => part.Length > 0 && part is not ("." or "..")));

    private static bool Plain(string text) => text.Length is > 0 and <= 512 && text.Trim() == text && !text.Any(char.IsControl);

    // A restored file name or property name is untrusted text; it must not reach a terminal as a control sequence.
    private static string Display(string text) => new([.. text.Select(static c => char.IsControl(c) ? '?' : c)]);
}
