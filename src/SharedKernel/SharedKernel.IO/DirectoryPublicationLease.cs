using System.Security.Cryptography;
using System.Text;

namespace SharedKernel.IO;

/// <summary>Identifies and exclusively owns the unpublished working directory for one destination.</summary>
internal sealed class DirectoryPublicationLease(FileStream lease, string stage) : IDisposable
{
    private const UnixFileMode PrivateDirectory = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;
    private const UnixFileMode PrivateFile = UnixFileMode.UserRead | UnixFileMode.UserWrite;

    /// <summary>Acquires the existing per-target lease or reserves a fresh generation identity.</summary>
    /// <exception cref="IOException">The lease is occupied or its existing marker is invalid.</exception>
    internal static DirectoryPublicationLease Open(string parent, string targetName)
    {
        var key = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(targetName)));
        var marker = "directory-publication-v1\n" + key + "\n";
        var file = new FileInfo(Path.Join(parent, ".directory-publication-" + key + ".lease"));
        if (!file.Exists && file.LinkTarget is null)
        {
            ReserveMarker(file.FullName, marker);
            file.Refresh();
        }

        if (!file.Exists || file.LinkTarget is not null || file.Length != marker.Length + 32
            || (!OperatingSystem.IsWindows() && file.UnixFileMode != PrivateFile))
        {
            throw new IOException("The directory publication lease is not a private regular marker.");
        }

        var handle = file.Open(FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        try
        {
            Span<byte> bytes = stackalloc byte[marker.Length + 32];
            handle.ReadExactly(bytes);
            var text = Encoding.ASCII.GetString(bytes);
            if (!text.StartsWith(marker, StringComparison.Ordinal) || !Guid.TryParseExact(text.AsSpan(marker.Length), "N", out var token))
            {
                throw new IOException("The directory publication lease has an invalid ownership marker.");
            }

            return new(handle, Path.Join(parent, ".directory-generation-" + token.ToString("N")));
        }
        catch
        {
            handle.Dispose();
            throw;
        }
    }

    /// <summary>Reserves one generation without replacing the marker committed by another initializer.</summary>
    internal static void ReserveMarker(string path, string marker)
    {
        try
        {
            SecureFile.WriteAllText(path, marker + Guid.NewGuid().ToString("N"), overwrite: false);
        }
        catch (IOException) when (File.Exists(path))
        {
            // Open validates the winning marker before reclaiming anything it names.
        }
    }

    /// <summary>Reclaims an interrupted generation and creates an empty private working directory.</summary>
    internal string CreateDirectory()
    {
        Clear();
        return (OperatingSystem.IsWindows() ? Directory.CreateDirectory(stage) : Directory.CreateDirectory(stage, PrivateDirectory)).FullName;
    }

    /// <inheritdoc />
    public void Dispose()
    {
        try
        {
            Clear();
        }
        finally
        {
            lease.Dispose();
        }
    }

    private void Clear()
    {
        var directory = new DirectoryInfo(stage);
        if (directory.LinkTarget is not null || File.Exists(stage))
        {
            throw new IOException("The reserved generation path is not a directory.");
        }

        if (directory.Exists)
        {
            directory.Delete(recursive: true);
        }
    }
}
