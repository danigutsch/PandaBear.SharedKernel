using System.Globalization;
using SharedKernel.ConfigurationFiles;
using SharedKernel.IO;

namespace SharedKernel.Backups.Restic;

/// <summary>Reads the file that a backup passes to restic as <c>--exclude-file</c>.</summary>
internal static class ExcludeFile
{
    private const int MaxBytes = 1024 * 1024;

    /// <summary>Returns the patterns, without the empty lines and the lines that start with <c>#</c>.</summary>
    /// <param name="root">The repository root.</param>
    /// <param name="path">The file, relative to the root.</param>
    /// <param name="home">The home directory in place of <c>$HOME</c>.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <exception cref="InvalidOperationException">The file is missing, reached through a link, too large, or has a pattern that is not supported.</exception>
    /// <exception cref="IOException">The file cannot be read.</exception>
    public static async Task<IReadOnlyList<ExcludePattern>> Read(string root, string path, string home, CancellationToken cancellationToken)
    {
        string text;
        try
        {
            text = await ConfigurationTextFile.Read(RepositoryPath.Parse(path).ResolveUnder(root), path, MaxBytes, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is FileNotFoundException or DirectoryNotFoundException)
        {
            throw new InvalidOperationException($"{path} does not exist.", exception);
        }
        catch (FormatException exception)
        {
            throw new InvalidOperationException(exception.Message, exception);
        }

        List<ExcludePattern> patterns = [];
        foreach (var (index, line) in text.Split('\n').Index())
        {
            var pattern = line.Trim();
            if (pattern.Length == 0 || pattern[0] == '#')
            {
                continue;
            }

            patterns.Add(ExcludePattern.Problem(pattern, BackupPlatform.Linux) is { } problem
                ? throw new InvalidOperationException(string.Create(CultureInfo.InvariantCulture, $"{path} line {index + 1}: The pattern {problem}"))
                : new ExcludePattern(pattern, BackupPlatform.Linux, home));
        }

        return patterns;
    }
}
