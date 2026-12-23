using System.Globalization;
using System.Text;
using SharedKernel.IO;

namespace SharedKernel.Repositories;

/// <summary>Verifies that the comments of the keys in an OpenSSH allowed signers file follow one naming pattern.</summary>
public static class SignerLabelVerifier
{
    private const int MaxBytes = 1024 * 1024;

    /// <summary>
    /// Parses every record of the allowed signers file with the OpenSSH rules (quoted principals, comma-separated lists,
    /// options with quoted values, key type, encoded key, comment) and compares the comment of each selected record with
    /// <paramref name="pattern"/>. A missing comment, a comment that does not follow the pattern, a name used by an earlier
    /// record and a line that is not a record fail the check. Failures name the line number and the expected pattern.
    /// Keys, principals and comments are never written out.
    /// </summary>
    /// <param name="path">The allowed signers file.</param>
    /// <param name="pattern">The expected comment, with <c>{name}</c> exactly once, such as <c>agents@{name}</c>.</param>
    /// <param name="principalGlob">
    /// Selects the records the rule applies to: those with a principal matching the glob, where <c>*</c> and <c>?</c> are
    /// wildcards. <see langword="null"/> selects every record.
    /// </param>
    /// <param name="output">Receives the success message.</param>
    /// <param name="error">Receives one line per failing record, or why the file could not be checked.</param>
    /// <param name="cancellationToken">Cancels the check.</param>
    /// <returns>0 when every selected record follows the pattern; 1 for a failing record, no selected record or an invalid pattern; 2 when the file cannot be read.</returns>
    /// <exception cref="ArgumentNullException">An argument other than <paramref name="principalGlob"/> is <see langword="null"/>.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
    public static async Task<int> Run(
        string path, string pattern, string? principalGlob, TextWriter output, TextWriter error, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(pattern);
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(error);

        if (!SignerLabelPattern.TryParse(pattern, out var parsed))
        {
            return await Report(error, ["The pattern must contain {name} exactly once."], 1, cancellationToken).ConfigureAwait(false);
        }

        string text;
        try
        {
            text = await Read(path, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidDataException or DecoderFallbackException)
        {
            return await Report(error, ["Cannot read the allowed signers file."], 2, cancellationToken).ConfigureAwait(false);
        }

        var (selected, failures) = Check(text, parsed, principalGlob);
        if (failures.Count == 0 && selected == 0)
        {
            failures.Add("No record is selected by the principal glob.");
        }

        return failures.Count == 0
            ? await Report(output, [$"Checked {selected.ToString(CultureInfo.InvariantCulture)} signer label(s)."], 0, cancellationToken).ConfigureAwait(false)
            : await Report(error, failures, 1, cancellationToken).ConfigureAwait(false);
    }

    private static async Task<string> Read(string path, CancellationToken ct)
    {
        var bytes = await BoundedReader.ReadFile(path, MaxBytes, ct).ConfigureAwait(false)
            ?? throw new InvalidDataException("The file is too large.");
        return new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true).GetString(bytes);
    }

    private static (int Selected, List<string> Failures) Check(string text, SignerLabelPattern pattern, string? glob)
    {
        var failures = new List<string>();
        var seen = new Dictionary<string, int>(StringComparer.Ordinal);
        var selected = 0;
        var number = 0;
        foreach (var raw in text.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n'))
        {
            number++;
            if (!TryParse(number, raw, failures, out var record) || record is not { } found
                || (glob is not null && !found.HasPrincipalMatching(glob)))
            {
                continue;
            }

            selected++;
            CheckLabel(found, pattern, seen, failures);
        }

        return (selected, failures);
    }

    private static bool TryParse(int number, string raw, List<string> failures, out SignerRecord? record)
    {
        try
        {
            record = SignerRecord.Parse(number, raw);
            return true;
        }
        catch (InvalidDataException)
        {
            record = null;
            failures.Add($"Line {number.ToString(CultureInfo.InvariantCulture)}: not a valid signer record.");
            return false;
        }
    }

    private static void CheckLabel(SignerRecord record, SignerLabelPattern pattern, Dictionary<string, int> seen, List<string> failures)
    {
        var line = record.Line.ToString(CultureInfo.InvariantCulture);
        var name = pattern.Match(record.Comment);
        if (name is null)
        {
            var problem = record.Comment.Length == 0 ? "has no comment" : "has a comment that does not follow the pattern";
            failures.Add($"Line {line}: {problem}; expected {pattern.Text}");
        }
        else if (!seen.TryAdd(name, record.Line))
        {
            failures.Add($"Line {line}: repeats the name of line {seen[name].ToString(CultureInfo.InvariantCulture)}; expected a unique {pattern.Text}");
        }
    }

    private static async Task<int> Report(TextWriter writer, IEnumerable<string> lines, int exitCode, CancellationToken ct)
    {
        foreach (var line in lines)
        {
            await writer.WriteLineAsync(line.AsMemory(), ct).ConfigureAwait(false);
        }

        return exitCode;
    }
}
