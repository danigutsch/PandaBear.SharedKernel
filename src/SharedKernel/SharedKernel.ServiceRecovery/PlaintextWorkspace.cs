using System.Security.Cryptography;
using System.Text;
using SharedKernel.IO;

namespace SharedKernel.ServiceRecovery;

/// <summary>Serializes access to a private per-operation scratch directory and reclaims its data on the next attempt after interruption.</summary>
internal sealed class PlaintextWorkspace(FileStream lease, string directory) : IDisposable
{
    /// <summary>Gets the directory reserved for sensitive decrypted or captured files.</summary>
    public string DirectoryPath { get; } = directory;

    /// <summary>Exclusively reserves the controller workspace and clears any plaintext left by the same interrupted operation.</summary>
    /// <exception cref="RecoveryException">The stable workspace is a filesystem link or has an invalid ownership marker.</exception>
    public static PlaintextWorkspace Open(string stage, string identity)
    {
        var hash = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(Environment.UserName + "\n" + stage + "\n" + identity)));
        var userDirectory = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolderOption.Create);
        if (!Path.IsPathFullyQualified(userDirectory))
        {
            throw new RecoveryException("A private controller application-data directory is required.");
        }

        var root = Path.Join(userDirectory, "service-recovery-" + hash);
        if (!Directory.Exists(root))
        {
            var candidate = root + "." + Guid.NewGuid().ToString("N");
            var fresh = OperatingSystem.IsWindows() ? Directory.CreateDirectory(candidate)
                : Directory.CreateDirectory(candidate, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            try
            {
                File.WriteAllText(Path.Join(fresh.FullName, "owner"), hash);
                using (File.Create(Path.Join(fresh.FullName, "lease")))
                {
                }

                Directory.Move(fresh.FullName, root);
            }
            catch (IOException) when (Directory.Exists(root))
            {
                fresh.Delete(recursive: true);
            }
        }

        var owner = new FileInfo(Path.Join(root, "owner"));
        var lockFile = new FileInfo(Path.Join(root, "lease"));
        if ((!OperatingSystem.IsWindows() && File.GetUnixFileMode(root) != (UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute))
            || new DirectoryInfo(root).LinkTarget is not null || owner.LinkTarget is not null || lockFile.LinkTarget is not null
            || !owner.Exists || !lockFile.Exists || BoundedReader.ReadAllText(owner.FullName, BoundedReader.TextFileLimit) != hash)
        {
            throw new RecoveryException("The recovery workspace ownership marker is invalid.");
        }

        var handle = lockFile.Open(FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        try
        {
            var path = Path.Join(root, "plaintext");
            Clear(path);
            Directory.CreateDirectory(path);
            return new(handle, path);
        }
        catch
        {
            handle.Dispose();
            throw;
        }
    }

    /// <summary>Clears sensitive data while the exclusive workspace reservation is held.</summary>
    public void Dispose()
    {
        try
        {
            Clear(DirectoryPath);
        }
        finally
        {
            lease.Dispose();
        }
    }

    private static void Clear(string path)
    {
        var existing = new DirectoryInfo(path);
        if (existing.LinkTarget is not null)
        {
            throw new RecoveryException("The plaintext workspace unexpectedly became a filesystem link.");
        }

        if (existing.Exists)
        {
            existing.Delete(recursive: true);
        }
    }
}
