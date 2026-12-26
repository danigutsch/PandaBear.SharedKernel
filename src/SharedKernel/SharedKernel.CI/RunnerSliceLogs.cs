using System.Text.RegularExpressions;

namespace SharedKernel.CI;

/// <summary>Tells the test logs of the slices with a runner of their own from the others by the directories that hold them.</summary>
internal static class RunnerSliceLogs
{
    /// <summary>
    /// Returns the <c>test.log</c> files below <paramref name="evidence"/> in ordinal order without those below a directory that the workflow
    /// names after a slice with a runner or one of its shards, as in <c>validation-windows-evidence</c> or <c>execution-windows-2</c>.
    /// </summary>
    /// <exception cref="InvalidOperationException">The configuration is missing or invalid.</exception>
    public static async Task<string[]> Without(string root, string evidence, CancellationToken ct)
    {
        var configuration = await CiConfigurationFile.Read(root, ct).ConfigureAwait(false);
        string[] slices = [.. configuration.Slices.Where(static slice => slice.Runner is not null).Select(static slice => slice.Name)];
        return [.. Directory.EnumerateFiles(evidence, "test.log", SearchOption.AllDirectories).Order(StringComparer.Ordinal).Where(log => !Path.GetRelativePath(evidence, log).Split('/', '\\').SkipLast(1).Any(directory =>
            slices.Any(slice => Regex.IsMatch(directory, @"\A(?:validation-|execution-)" + Regex.Escape(slice) + @"(?:-[0-9]+)?(?:-evidence)?\z", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1)))))];
    }
}
