using System.Globalization;
using System.Text.Json;
using SharedKernel.IO;

namespace SharedKernel.Backups.Restic;

/// <summary>Checks that the report of a backup is recent and of a complete backup. It runs on any system and changes nothing.</summary>
public static class BackupReportCheck
{
    private const int MaxBytes = 1024 * 1024;

    /// <summary>Checks the report. Its texts are not quoted, because they can name files and the problem can leave the host.</summary>
    /// <param name="path">The absolute path of the report.</param>
    /// <param name="maxAgeDays">The largest age of the report in days.</param>
    /// <param name="time">The clock that the age is measured with.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The problem, or <see langword="null"/> for a recent complete backup.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> or <paramref name="time"/> is <see langword="null"/>.</exception>
    public static async Task<string?> Run(string path, int maxAgeDays, TimeProvider time, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(time);

        // WHY: A relative path would depend on the directory of the timer that runs the check.
        if (!Path.IsPathFullyQualified(path))
        {
            return "The path of the backup report is not absolute on this host.";
        }

        try
        {
            var stream = File.OpenRead(path);
            await using var scope = stream.ConfigureAwait(false);
            var content = await BoundedReader.ReadToEnd(stream, MaxBytes, cancellationToken).ConfigureAwait(false);
            return content is null ? Unreadable : Read(content, maxAgeDays, time);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException)
        {
            return Unreadable;
        }
    }

    private const string Unreadable = "The backup report could not be read.";

    private static string? Read(byte[] content, int maxAgeDays, TimeProvider time)
    {
        using var document = JsonDocument.Parse(content);
        var root = document.RootElement;
        if (root.ValueKind != JsonValueKind.Object
            || !root.TryGetProperty("result", out var result) || result.ValueKind != JsonValueKind.String
            || !root.TryGetProperty("finished", out var finished) || finished.ValueKind != JsonValueKind.String || !finished.TryGetDateTimeOffset(out var end)
            || !root.TryGetProperty("errors", out var errors) || errors.ValueKind != JsonValueKind.Number || !errors.TryGetInt32(out var count))
        {
            return Unreadable;
        }

        if (!result.ValueEquals("complete"))
        {
            var kind = result.ValueEquals("incomplete") ? "incomplete" : result.ValueEquals("refused") ? "refused" : "failed";
            return string.Create(CultureInfo.InvariantCulture, $"The last backup is {kind}, with {count} errors.");
        }

        return time.GetUtcNow() - end > TimeSpan.FromDays(maxAgeDays)
            ? string.Create(CultureInfo.InvariantCulture, $"The last backup report is older than {maxAgeDays} days.")
            : null;
    }
}
