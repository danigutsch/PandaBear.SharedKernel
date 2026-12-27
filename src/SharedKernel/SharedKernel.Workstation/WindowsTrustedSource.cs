using System.Runtime.Versioning;
using SharedKernel.IO;

namespace SharedKernel.Workstation;

/// <summary>
/// Reads a file that decides what an elevated process does. Only the running account, the administrators, and the system may be able to change
/// it, its directories, and the root of the repository. The directories above the root are not checked. SharedKernel.Packages and
/// SharedKernel.Secrets compile this file too.
/// </summary>
[SupportedOSPlatform("windows")]
internal static class WindowsTrustedSource
{
    /// <summary>Checks the directories, opens the file, and reads it after a check of the open file.</summary>
    /// <param name="root">The absolute root of the repository.</param>
    /// <param name="file">The path below the root with <c>/</c> separators.</param>
    /// <param name="limit">The largest size in bytes.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The content, or <see langword="null"/> when the file is larger.</returns>
    /// <exception cref="InvalidOperationException">Another account can change the file or a directory, or one of them is a link.</exception>
    /// <exception cref="IOException">The file or a directory does not exist or cannot be read.</exception>
    public static async Task<byte[]?> Read(string root, string file, int limit, CancellationToken cancellationToken)
    {
        var account = WindowsAccess.CurrentAccount().Value;
        WindowsAccess.RequireTrustedDirectory(root, account);
        var path = root;
        foreach (var name in file.Split('/')[..^1])
        {
            path = Path.Join(path, name);
            WindowsAccess.RequireTrustedDirectory(path, account);
        }

        var stream = OpenTrusted(Path.Join(root, file), account);
        await using (stream.ConfigureAwait(false))
        {
            return await BoundedReader.ReadToEnd(stream, limit, cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>Opens a file that others may read, but only the account, the administrators, and the system can change.</summary>
    /// <exception cref="InvalidOperationException">Another account can change the file, or it is a link.</exception>
    private static FileStream OpenTrusted(string path, string account)
    {
        FileStream stream = new(path, FileMode.Open, FileAccess.Read, FileShare.Read, bufferSize: 0);
        try
        {
            return WindowsAccess.Describe(stream.GetAccessControl(), File.GetAttributes(path)).IsTrustedAncestor(account)
                ? stream
                : throw new InvalidOperationException($"{path} must be a file that only the account, administrators, and the system can change.");
        }
        catch
        {
            stream.Dispose();
            throw;
        }
    }
}
