using System.CommandLine;
using System.Text;
using System.Text.Json.Nodes;
using SharedKernel.IO;

namespace SharedKernel.Inventory.Tool;

/// <summary>The local inputs of a window check, read and checked completely before the server is asked anything.</summary>
/// <param name="Candidates">The identifiers allowed to leave, sorted and distinct.</param>
/// <param name="Rows">The newest report record of every exported file.</param>
internal sealed record ImmichWindowInputs(IReadOnlyList<string> Candidates, Dictionary<string, JsonObject> Rows)
{
    private const int MaxCandidatesBytes = 16_777_216;

    /// <summary>Reads the reports and the candidate list, or says why the check cannot start and returns <see langword="null"/>.</summary>
    /// <exception cref="InvalidDataException">A file is oversized or a report is not a list of records with files.</exception>
    /// <exception cref="IOException">A file cannot be read.</exception>
    internal static async Task<ImmichWindowInputs?> Read(InvocationConfiguration io, ImmichWindowFormat format, string candidatesPath, string[] reports, CancellationToken ct)
    {
        if (reports.Where(static report => !File.Exists(report)).ToArray() is { Length: > 0 } absent)
        {
            await io.Error.WriteLineAsync($"No such report: {string.Join(", ", absent.Select(ForgejoOutputText.Clean))}".AsMemory(), ct).ConfigureAwait(false);
            return null;
        }

        var bytes = await BoundedReader.ReadFile(candidatesPath, MaxCandidatesBytes, ct).ConfigureAwait(false) ?? throw new InvalidDataException("The candidate file is larger than 16 MiB.");
        string[] candidates = [.. Encoding.UTF8.GetString(bytes).Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)];
        if (candidates.Length == 0)
        {
            await io.Error.WriteLineAsync("The candidate file lists no identifiers; check the query that wrote it.".AsMemory(), ct).ConfigureAwait(false);
            return null;
        }

        var rows = await ImmichWindowReports.Latest(reports, format, ct).ConfigureAwait(false);
        return await Unowned(io, format, rows, ct).ConfigureAwait(false) ? null : new(candidates, rows);
    }

    // A failure that names no photograph could belong to any photograph of the window, so its presence verifies nothing.
    private static async Task<bool> Unowned(InvocationConfiguration io, ImmichWindowFormat format, Dictionary<string, JsonObject> rows, CancellationToken ct)
    {
        var unowned = rows.Where(pair => !ImmichWindowReports.Marked(pair.Value, format.IdentifierField) && ImmichWindowReports.Failure(pair.Value, format.FailureFields) is not null).ToArray();
        foreach (var (name, row) in unowned)
        {
            await io.Error.WriteLineAsync($"failed, no photo attached: {ForgejoOutputText.Clean(name)}: {ForgejoOutputText.Clean(ImmichWindowReports.Failure(row, format.FailureFields)!)}".AsMemory(), ct).ConfigureAwait(false);
        }

        if (unowned.Length > 0)
        {
            await io.Error.WriteLineAsync("A failure nobody owns could belong to any photo here; nothing verified.".AsMemory(), ct).ConfigureAwait(false);
        }

        return unowned.Length > 0;
    }
}
