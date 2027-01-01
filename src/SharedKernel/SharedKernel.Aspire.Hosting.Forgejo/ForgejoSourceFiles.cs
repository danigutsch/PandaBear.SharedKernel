using SharedKernel.IO;

namespace Aspire.Hosting;

/// <summary>Reads the files that a repository starts with.</summary>
internal static class ForgejoSourceFiles
{
    private static readonly HashSet<string> SkippedFolders = new([".git", "bin", "obj"], StringComparer.OrdinalIgnoreCase);

    /// <summary>Reads every file below a folder, hidden ones included, without following links and without <c>.git</c>, <c>bin</c> and <c>obj</c>.</summary>
    /// <param name="folder">The absolute path of the folder.</param>
    /// <param name="ct">Cancels reading.</param>
    /// <returns>The content by path relative to the folder, with forward slashes, in ordinal order.</returns>
    /// <exception cref="DirectoryNotFoundException">The folder does not exist.</exception>
    public static async Task<IReadOnlyList<(string Path, byte[] Content)>> Read(string folder, CancellationToken ct)
    {
        var options = new EnumerationOptions { RecurseSubdirectories = false, AttributesToSkip = FileAttributes.ReparsePoint };
        List<(string Path, byte[] Content)> files = [];
        Stack<string> pending = new([folder]);
        while (pending.TryPop(out var current))
        {
            foreach (var child in Directory.EnumerateDirectories(current, "*", options).Where(static path => !SkippedFolders.Contains(Path.GetFileName(path))))
            {
                pending.Push(child);
            }

            foreach (var file in Directory.EnumerateFiles(current, "*", options))
            {
                files.Add((Path.GetRelativePath(folder, file).Replace(Path.DirectorySeparatorChar, '/'), await BoundedReader.ReadAllBytes(file, BoundedReader.ReportFileLimit, ct).ConfigureAwait(false)));
            }
        }

        return [.. files.OrderBy(static file => file.Path, StringComparer.Ordinal)];
    }
}
