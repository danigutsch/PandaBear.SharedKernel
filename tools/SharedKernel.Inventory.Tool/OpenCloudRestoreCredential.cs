
using SharedKernel.IO;

namespace SharedKernel.Inventory.Tool;

/// <summary>Reads the credential that a restore check logs in with, without ever showing it.</summary>
internal static class OpenCloudRestoreCredential
{
    private const int MaxTokenFile = 4096;
    private const UnixFileMode Others = UnixFileMode.GroupRead | UnixFileMode.GroupWrite | UnixFileMode.GroupExecute | UnixFileMode.OtherRead | UnixFileMode.OtherWrite | UnixFileMode.OtherExecute;

    /// <summary>Reads a transient local app token, refusing a link, a directory, a file that other users can touch, an oversized file or an empty one.</summary>
    /// <returns>The token, or <see langword="null"/> when the file is missing or unsafe.</returns>
    public static async Task<string?> PrivateToken(string path, CancellationToken ct)
    {
        try
        {
            var info = new FileInfo(path);
            if (!info.Exists || info.LinkTarget is not null || info.Attributes.HasFlag(FileAttributes.Directory) || info.Length > MaxTokenFile
                || (!OperatingSystem.IsWindows() && (info.UnixFileMode & Others) != 0))
            {
                return null;
            }

            var content = await BoundedReader.ReadAllText(path, BoundedReader.TextFileLimit, ct).ConfigureAwait(false);
            var token = content.Trim();
            return token.Length == 0 ? null : token;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

}
