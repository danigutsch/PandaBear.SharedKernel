using System.Security.Cryptography;
using System.Text;
using SharedKernel.IO;
using SharedKernel.Processes;

namespace SharedKernel.Secrets.Review;

/// <summary>Edits the memory-backed plaintext file that SOPS passes to its editor.</summary>
public static class BufferEditor
{
    /// <summary>The private argument that identifies a buffer handed to this process by SOPS.</summary>
    public const string Switch = "--edit-sops-buffer";
    private const int Limit = 16 * 1024 * 1024;
    private static readonly UTF8Encoding Utf8 = new(false, true);

    /// <summary>Runs the built-in editor on a file inside the SOPS private memory-backed directory.</summary>
    /// <exception cref="ArgumentNullException">A required argument is <see langword="null"/>.</exception>
    public static int Run(string file, string? root, string? home, bool isTerminal, Func<string, Func<string>, string?> review)
    {
        ArgumentNullException.ThrowIfNull(file);
        ArgumentNullException.ThrowIfNull(review);
        if (OperatingSystem.IsWindows() || !isTerminal)
        {
            return ToolExitCodes.NoResult;
        }

        try
        {
            if (string.IsNullOrEmpty(root) || !Path.IsPathFullyQualified(root) || !Path.IsPathFullyQualified(file)
                || !string.Equals(root, home, StringComparison.Ordinal)
                || new DirectoryInfo(root).LinkTarget is not null || new DriveInfo(root).DriveFormat is not ("tmpfs" or "ramfs")
                || File.GetUnixFileMode(root) != (UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute))
            {
                return ToolExitCodes.NoResult;
            }

            // WHY: Resolve every component again before opening the SOPS buffer. Cancellation only closes this handle.
            var path = RepositoryPath.Parse(Path.GetRelativePath(root, file)).ResolveUnder(root);
            using var stream = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
            if (stream.Length is > Limit or 0)
            {
                return ToolExitCodes.NoResult;
            }

            string? replacement = review("SOPS document", () => Read(stream));
            if (replacement is not null)
            {
                if (Utf8.GetByteCount(replacement) > Limit)
                {
                    return ToolExitCodes.NoResult;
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

            return ToolExitCodes.Success;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException or InvalidOperationException)
        {
            // WHY: Child diagnostics must never quote the buffer's path or contents.
            return ToolExitCodes.NoResult;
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
