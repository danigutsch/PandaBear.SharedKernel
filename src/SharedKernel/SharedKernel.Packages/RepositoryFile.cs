using SharedKernel.ConfigurationFiles;
using SharedKernel.IO;
using SharedKernel.Workstation;

namespace SharedKernel.Packages;

/// <summary>
/// Reads the files of a repository that decide what runs through <c>sudo</c>, or who can read a secret. Only the running account or root may be
/// able to change such a file, or a directory from the root of the file system down to it. On Windows a caller can ask for the rule of
/// <see cref="WindowsTrustedSource"/>, and nothing checks it otherwise.
/// SharedKernel.Secrets compiles this file too, so both libraries have the same rule.
/// </summary>
internal static class RepositoryFile
{
    /// <summary>What happens with a file that decides what runs through <c>sudo</c>, for the message.</summary>
    public const string Elevated = "This command can run programs through sudo";

    /// <summary>Reads a file.</summary>
    /// <param name="root">The root of the repository. Except on Windows, its path must not lead through a link.</param>
    /// <param name="file">The file below the root.</param>
    /// <param name="maxBytes">The largest size in bytes.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The content, or <see langword="null"/> when the file is larger.</returns>
    /// <exception cref="InvalidOperationException">A link is on the path, or another account can change the file or a directory.</exception>
    /// <exception cref="FileNotFoundException">The file does not exist.</exception>
    /// <exception cref="IOException">The file or a directory cannot be read.</exception>
    /// <exception cref="UnauthorizedAccessException">Access is denied.</exception>
    public static async Task<byte[]?> Read(string root, RepositoryPath file, int maxBytes, CancellationToken cancellationToken) =>
        await Read(root, file, Elevated, checksWindows: false, maxBytes, cancellationToken).ConfigureAwait(false);

    /// <summary>Reads a strict JSON configuration of at most 1 MiB.</summary>
    /// <param name="root">The root of the repository. Except on Windows, its path must not lead through a link.</param>
    /// <param name="path">The path of the file below the root.</param>
    /// <param name="use">What happens with the file, for the message.</param>
    /// <param name="checksWindows">Whether Windows checks too that no other account can change the file.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <exception cref="InvalidOperationException">A link is on the path, another account can change the file or a directory, or the file is missing or larger.</exception>
    /// <exception cref="IOException">The file or a directory cannot be read.</exception>
    /// <exception cref="UnauthorizedAccessException">Access is denied.</exception>
    public static async Task<byte[]> ReadConfiguration(string root, string path, string use, bool checksWindows, CancellationToken cancellationToken)
    {
        try
        {
            return await Read(root, RepositoryPath.Parse(path), use, checksWindows, JsonConfigurationFile.MaxBytes, cancellationToken).ConfigureAwait(false)
                ?? throw new InvalidOperationException($"{path} is larger than 1 MiB.");
        }
        catch (FileNotFoundException exception)
        {
            throw new InvalidOperationException($"{path} does not exist.", exception);
        }
    }

    /// <summary>Reads a file.</summary>
    /// <param name="root">The root of the repository. Except on Windows, its path must not lead through a link.</param>
    /// <param name="file">The file below the root.</param>
    /// <param name="use">What happens with the file, for the message.</param>
    /// <param name="checksWindows">Whether Windows checks too that no other account can change the file.</param>
    /// <param name="maxBytes">The largest size in bytes.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The content, or <see langword="null"/> when the file is larger.</returns>
    /// <exception cref="InvalidOperationException">A link is on the path, or another account can change the file or a directory.</exception>
    /// <exception cref="FileNotFoundException">The file does not exist.</exception>
    /// <exception cref="IOException">The file or a directory cannot be read.</exception>
    /// <exception cref="UnauthorizedAccessException">Access is denied.</exception>
    public static async Task<byte[]?> Read(string root, RepositoryPath file, string use, bool checksWindows, int maxBytes, CancellationToken cancellationToken)
    {
        try
        {
            var path = file.ResolveUnder(root);
            if (!Path.Exists(path))
            {
                throw new FileNotFoundException($"{file.Value} does not exist.");
            }

            return OperatingSystem.IsWindows()
                ? checksWindows
                    ? await WindowsTrustedSource.Read(root, file.Value, maxBytes, cancellationToken).ConfigureAwait(false)
                    : await BoundedReader.ReadFile(path, maxBytes, cancellationToken).ConfigureAwait(false)
                : OperatingSystem.IsLinux()
                    ? await TrustedSource.Read(WithoutLinks(root), file, use, maxBytes, cancellationToken).ConfigureAwait(false)
                    : await UnixTrustedFile.Read(WithoutLinks(root), file, use, maxBytes, cancellationToken).ConfigureAwait(false);
        }
        catch (InvalidOperationException exception)
        {
            throw new InvalidOperationException($"{file.Value}: {exception.Message}", exception);
        }
    }

    /// <summary>Returns the absolute root, which must have no link in its path.</summary>
    /// <remarks>If each read resolved the links itself, a link that changes between two reads would mix the files of two repositories.</remarks>
    private static string WithoutLinks(string root)
    {
        var path = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));
        return Path.TrimEndingDirectorySeparator(FilePaths.ResolveLinks(path)) == path
            ? path
            : throw new InvalidOperationException("The path of the root leads through a symbolic link. Resolve it once, and pass the result to every read.");
    }

    /// <summary>Requires what <see cref="Read(string, RepositoryPath, int, CancellationToken)"/> requires of a file, without reading it. A missing file is accepted.</summary>
    /// <param name="root">The root of the repository.</param>
    /// <param name="file">The file below the root.</param>
    /// <param name="cancellationToken">Cancels the check.</param>
    /// <exception cref="InvalidOperationException">A link is on the path, or another account can change the file or a directory.</exception>
    /// <exception cref="IOException">The file or a directory cannot be read.</exception>
    /// <exception cref="UnauthorizedAccessException">Access is denied.</exception>
    public static async Task RequireTrusted(string root, RepositoryPath file, CancellationToken cancellationToken)
    {
        try
        {
            _ = await Read(root, file, 0, cancellationToken).ConfigureAwait(false);
        }
        catch (FileNotFoundException)
        {
            // WHY: The phase that needs the file reports it, or downloads the file instead.
        }
    }
}
