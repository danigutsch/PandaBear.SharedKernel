using SharedKernel.IO;

namespace SharedKernel.GitHubApp;

/// <summary>
/// A file that holds one short-lived token, so that a process that must not read the App's private key can still use
/// what the key minted. The file has mode 0600 and is replaced whole, and a file that other users can reach is refused.
/// </summary>
public static class TokenFile
{
    private const int MaxFileBytes = 4096;
    private const UnixFileMode OwnerOnly = UnixFileMode.UserRead | UnixFileMode.UserWrite;

    /// <summary>
    /// Writes <paramref name="token"/> and a line feed to <paramref name="path"/> with mode 0600. The text is staged in a
    /// sibling temporary file that is created with that mode and then renamed over the destination, so a reader sees the
    /// previous token or the new one, never a part of either.
    /// </summary>
    /// <param name="path">The destination file, in an existing directory.</param>
    /// <param name="token">The token.</param>
    /// <exception cref="ArgumentException">An argument is <see langword="null"/>, empty, or white space.</exception>
    /// <exception cref="IOException">The file cannot be written.</exception>
    public static void Write(string path, string token)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentException.ThrowIfNullOrWhiteSpace(token);
        SecureFile.WriteAllText(path, token + "\n", overwrite: true);
    }

    /// <summary>Reads the token of <paramref name="path"/> without the white space around it.</summary>
    /// <param name="path">The token file.</param>
    /// <returns>The token. Send it as a credential only; never print it.</returns>
    /// <exception cref="ArgumentException"><paramref name="path"/> is <see langword="null"/>, empty, or white space.</exception>
    /// <exception cref="GitHubAppException">
    /// The file does not exist, cannot be read, has a mode wider than 0600 (not checked on Windows), is larger than 4096
    /// bytes, or does not hold exactly one token of visible ASCII characters. The message never repeats the content.
    /// </exception>
    public static string Read(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        if (!File.Exists(path))
        {
            throw new GitHubAppException($"The token file '{path}' does not exist.") { Failure = GitHubAppFailure.Credentials };
        }

        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            RequireOwnerOnly(path, stream);
            var content = BoundedReader.ReadToEnd(stream, MaxFileBytes)
                ?? throw new GitHubAppException($"The token file '{path}' is larger than {MaxFileBytes} bytes.") { Failure = GitHubAppFailure.Credentials };
            using var reader = new StreamReader(new MemoryStream(content));
            var token = reader.ReadToEnd().Trim();
            return token.Length > 0 && token.All(static character => character is > ' ' and <= '~')
                ? token
                : throw new GitHubAppException($"The token file '{path}' does not hold one token.") { Failure = GitHubAppFailure.Credentials };
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            throw new GitHubAppException($"The token file '{path}' cannot be read.", exception) { Failure = GitHubAppFailure.Credentials };
        }
    }

    private static void RequireOwnerOnly(string path, FileStream stream)
    {
        if (OperatingSystem.IsWindows())
        {
            if (!WindowsOwnerOnly.IsClosed(stream))
            {
                throw new GitHubAppException($"The token file '{path}' {WindowsOwnerOnly.Refusal}.") { Failure = GitHubAppFailure.Credentials };
            }

            return;
        }

        var mode = File.GetUnixFileMode(stream.SafeFileHandle);
        if ((mode & ~OwnerOnly) != 0)
        {
            throw new GitHubAppException($"The token file '{path}' has mode {Convert.ToString((int)mode, 8).PadLeft(4, '0')}, which is wider than 0600; other users could read the token.") { Failure = GitHubAppFailure.Credentials };
        }
    }
}
