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
    /// <param name="home">The declared home directory in place of <c>$HOME</c>, or <see langword="null"/>.</param>
    /// <param name="homeMember">The path of the member that declares the home directory.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <exception cref="InvalidOperationException">
    /// The file is missing, reached through a link, too large, or cannot be read, or it has a pattern that is not supported or needs a home directory.
    /// </exception>
    public static async Task<IReadOnlyList<ExcludePattern>> Read(string root, string path, string? home, string homeMember, CancellationToken cancellationToken)
    {
        var text = await ReadText(root, path, cancellationToken).ConfigureAwait(false);
        List<ExcludePattern> patterns = [];
        foreach (var (index, line) in text.Split('\n').Index())
        {
            var pattern = line.Trim();
            if (pattern.Length == 0 || pattern[0] == '#')
            {
                continue;
            }

            var problem = ExcludePattern.Problem(pattern, BackupPlatform.Linux)
                ?? (home is null && ExcludePattern.NeedsHome(pattern) ? $"starts with $HOME, so {BackupsConfiguration.RelativePath} needs {homeMember}." : null);
            patterns.Add(problem is null
                ? new ExcludePattern(pattern, BackupPlatform.Linux, home)
                : throw new InvalidOperationException(string.Create(CultureInfo.InvariantCulture, $"{path} line {index + 1}: The pattern {problem}")));
        }

        return patterns;
    }

    private static async Task<string> ReadText(string root, string path, CancellationToken cancellationToken)
    {
        try
        {
            return await ConfigurationTextFile.Read(RepositoryPath.Parse(path).ResolveUnder(root), path, MaxBytes, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is FileNotFoundException or DirectoryNotFoundException)
        {
            throw new InvalidOperationException($"{path} does not exist.", exception);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            throw new InvalidOperationException($"{path} cannot be read.", exception);
        }
        catch (InvalidOperationException exception)
        {
            throw new InvalidOperationException($"{path}: {exception.Message}", exception);
        }
        catch (FormatException exception)
        {
            throw new InvalidOperationException(exception.Message, exception);
        }
    }
}
