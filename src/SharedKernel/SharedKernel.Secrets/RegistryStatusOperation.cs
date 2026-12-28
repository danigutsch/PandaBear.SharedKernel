using System.Globalization;
using System.Text;
using SharedKernel.Processes;

namespace SharedKernel.Secrets;

/// <summary>
/// Judges every credential that <c>.config/sharedkernel-secrets-registry.json</c> declares: whether its file stores the key, and whether the
/// recorded date is within the maximum age. It also reports a stored key that no entry declares. It reads names and dates only, decrypts
/// nothing, and starts no process.
/// </summary>
internal static class RegistryStatusOperation
{
    private const string DateFormat = "yyyy-MM-dd";

    /// <summary>
    /// Returns 0 when every declared credential is stored and within its age, 1 when one is missing, overdue, due within the asked days, has an
    /// age that cannot be judged, or a stored key is not declared, and 2 when a file cannot be read. A file that cannot be read outranks the rest.
    /// </summary>
    /// <exception cref="InvalidOperationException">The registry file is invalid or declares nothing, or the settings are invalid.</exception>
    public static async Task<int> Run(string root, RegistryStatusSettings settings, TextWriter output, TextWriter error, CancellationToken cancellationToken)
    {
        if (settings.DueWithinDays < 0)
        {
            throw new InvalidOperationException("--due-within must be 0 or more days.");
        }

        var credentials = await RegistryFile.Read(root, cancellationToken).ConfigureAwait(false);
        if (credentials.Count == 0)
        {
            throw new InvalidOperationException($"{RegistryFile.RelativePath} declares no credential, so nothing was checked.");
        }

        var today = DateOnly.FromDateTime(settings.TimeProvider.GetUtcNow().UtcDateTime);
        Tally tally = new();
        foreach (var file in credentials.GroupBy(static credential => credential.File.Value, StringComparer.Ordinal))
        {
            var declared = file.ToArray();
            var stored = await StoredNames(root, declared[0], cancellationToken).ConfigureAwait(false);
            if (stored.Problem is not null)
            {
                tally.Unreadable++;
                await EscapedOutput.Line(error, $"{file.Key}: unreadable, {stored.Problem}", cancellationToken).ConfigureAwait(false);
                continue;
            }

            foreach (var credential in declared)
            {
                await EscapedOutput.Line(output, $"{file.Key}#{credential.Key}: {Judge(credential, stored, today, settings.DueWithinDays, tally)}", cancellationToken).ConfigureAwait(false);
            }

            foreach (var name in stored.Names.Except(declared.Select(static credential => credential.Key), StringComparer.Ordinal))
            {
                tally.Undeclared++;
                await EscapedOutput.Line(output, $"{file.Key}#{name}: stored but not declared", cancellationToken).ConfigureAwait(false);
            }
        }

        await EscapedOutput.Line(
            output,
            string.Create(CultureInfo.InvariantCulture, $"{credentials.Count} credentials declared: {tally.Present} present, {tally.Missing} missing, {tally.Overdue} overdue, {tally.Due} due within {settings.DueWithinDays} days, {tally.Undated} without a usable date. {tally.Undeclared} stored keys are not declared, {tally.Unreadable} files cannot be read."),
            cancellationToken).ConfigureAwait(false);
        if (tally.Unreadable > 0)
        {
            return ToolExitCodes.NoResult;
        }

        return tally.Missing + tally.Overdue + tally.Due + tally.Undated + tally.Undeclared > 0 ? ToolExitCodes.Failed : ToolExitCodes.Success;
    }

    private static string Judge(RegistryCredential credential, StoredFile stored, DateOnly today, int dueWithinDays, Tally tally)
    {
        if (!stored.Exists)
        {
            tally.Missing++;
            return "missing, the file does not exist";
        }

        if (!stored.Names.Contains(credential.Key, StringComparer.Ordinal))
        {
            tally.Missing++;
            return "missing, the file has no such key";
        }

        if (credential.LastChanged is not { } changed)
        {
            if (credential.MaxAgeDays is not { } undatedLimit)
            {
                tally.Present++;
                return "present";
            }

            tally.Undated++;
            return string.Create(CultureInfo.InvariantCulture, $"no date, a maximum age of {undatedLimit} days needs lastChanged");
        }

        var date = changed.ToString(DateFormat, CultureInfo.InvariantCulture);
        var age = today.DayNumber - changed.DayNumber;
        if (age < 0)
        {
            tally.Undated++;
            return $"the date {date} is in the future";
        }

        if (credential.MaxAgeDays is not { } limit)
        {
            tally.Present++;
            return string.Create(CultureInfo.InvariantCulture, $"present, changed {date}, {age} days ago");
        }

        if (age > limit)
        {
            tally.Overdue++;
            return string.Create(CultureInfo.InvariantCulture, $"overdue, changed {date}, {age} days ago, maximum {limit}");
        }

        if (dueWithinDays > 0 && limit - age <= dueWithinDays)
        {
            tally.Due++;
            return string.Create(CultureInfo.InvariantCulture, $"due in {limit - age} days, changed {date}, {age} days ago, maximum {limit}");
        }

        tally.Present++;
        return string.Create(CultureInfo.InvariantCulture, $"present, changed {date}, {age} days ago, maximum {limit}");
    }

    private static async Task<StoredFile> StoredNames(string root, RegistryCredential credential, CancellationToken cancellationToken)
    {
        var resolved = credential.File.ResolveUnder(root);
        if (resolved.IsFailure)
        {
            return StoredFile.Unreadable(resolved.ErrorDetails?.Detail ?? "The path cannot be resolved.");
        }

        if (!File.Exists(resolved.Value))
        {
            return Directory.Exists(resolved.Value) ? StoredFile.Unreadable("The path names a directory.") : StoredFile.Absent;
        }

        var (ciphertext, problem) = await SopsDocumentFile.Read(root, credential.File.Value, SopsFileLimits.MaxBytes, cancellationToken).ConfigureAwait(false);
        if (problem is not null)
        {
            return StoredFile.Unreadable(problem);
        }

        return SopsDocumentNames.TopLevel(Encoding.UTF8.GetString(ciphertext), credential.Format) is { } names
            ? new StoredFile(Exists: true, names, Problem: null)
            : StoredFile.Unreadable("The file is not a SOPS document with one 'sops' block.");
    }

    private sealed record StoredFile(bool Exists, IReadOnlyList<string> Names, string? Problem)
    {
        public static StoredFile Absent { get; } = new(Exists: false, [], Problem: null);

        public static StoredFile Unreadable(string problem) => new(Exists: false, [], problem);
    }

    private sealed class Tally
    {
        public int Present { get; set; }

        public int Missing { get; set; }

        public int Overdue { get; set; }

        public int Due { get; set; }

        public int Undated { get; set; }

        public int Undeclared { get; set; }

        public int Unreadable { get; set; }
    }
}
