using System.Security.Cryptography;
using System.Text;
using SharedKernel.IO;

namespace SharedKernel.Secrets.Tool;

/// <summary>Edits the memory-backed plaintext file that SOPS passes to its editor.</summary>
internal static class BufferEditor
{
    /// <summary>The private argument that identifies a buffer handed to this process by SOPS.</summary>
    internal const string Switch = "--edit-sops-buffer";
    private const int Limit = 16 * 1024 * 1024;
    private static readonly UTF8Encoding Utf8 = new(false, true);

    /// <summary>Runs the built-in editor on a file inside the SOPS private memory-backed directory.</summary>
    internal static int Run(string file, string? root, string? home, bool isTerminal, Func<string, Func<string>, string?> review)
    {
        if (OperatingSystem.IsWindows() || !isTerminal)
        {
            return SecretsExitCodes.Failure;
        }

        try
        {
            if (string.IsNullOrEmpty(root) || !Path.IsPathFullyQualified(root) || !Path.IsPathFullyQualified(file)
                || !string.Equals(root, home, StringComparison.Ordinal)
                || new DirectoryInfo(root).LinkTarget is not null || new DriveInfo(root).DriveFormat is not ("tmpfs" or "ramfs")
                || File.GetUnixFileMode(root) != (UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute))
            {
                return SecretsExitCodes.Failure;
            }

            // Resolve every component again before opening the SOPS buffer. Cancellation only closes this handle.
            var path = RepositoryPath.Parse(Path.GetRelativePath(root, file)).ResolveUnder(root);
            using var stream = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
            if (stream.Length is > Limit or 0)
            {
                return SecretsExitCodes.Failure;
            }

            string? replacement = review("SOPS document", () => Read(stream));
            if (replacement is not null)
            {
                if (Utf8.GetByteCount(replacement) > Limit)
                {
                    return SecretsExitCodes.Failure;
                }

                byte[] bytes = Utf8.GetBytes(replacement);
                try
                {
                    stream.Position = 0;
                    stream.Write(bytes);
                    stream.SetLength(bytes.Length);
                    stream.Flush(flushToDisk: true);
                }
                finally
                {
                    CryptographicOperations.ZeroMemory(bytes);
                }
            }

            return SecretsExitCodes.Success;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException or InvalidOperationException)
        {
            // Child diagnostics must never quote the buffer's path or contents.
            return SecretsExitCodes.Failure;
        }
    }

    private static string Read(FileStream stream)
    {
        long length = stream.Length;
        if (length is <= 0 or > Limit)
        {
            throw new IOException("The current SOPS buffer is empty or exceeds the size limit.");
        }

        byte[] buffer = new byte[(int)length];
        try
        {
            stream.Position = 0;
            stream.ReadExactly(buffer);
            return Utf8.GetString(buffer);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(buffer);
        }
    }
}
