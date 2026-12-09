using SharedKernel.IO;

namespace SharedKernel.Inventory.Tool;

/// <summary>The two files of a PostgreSQL TLS identity, named as PostgreSQL's defaults name them, so that <c>ssl=on</c> needs no path setting.</summary>
internal static class PostgresTlsFiles
{
    /// <summary>The private key file.</summary>
    internal const string KeyName = "server.key";

    /// <summary>The certificate file.</summary>
    internal const string CertificateName = "server.crt";

    /// <summary>Returns the names of the files that already exist in <paramref name="directory"/>, so that minting never replaces one by accident.</summary>
    /// <param name="directory">The output directory, which need not exist.</param>
    internal static IReadOnlyList<string> Existing(string directory)
        => [.. new[] { CertificateName, KeyName }.Where(name => File.Exists(Path.Join(directory, name)) || Directory.Exists(Path.Join(directory, name)))];

    /// <summary>Writes the certificate first and the private key last, each atomically and owner-only on Unix.</summary>
    /// <param name="directory">The output directory, created owner-only on Unix when it does not exist.</param>
    /// <param name="identity">What to write.</param>
    /// <param name="replace">Whether existing files may be replaced.</param>
    /// <param name="ct">Cancels the write.</param>
    /// <exception cref="IOException">A file cannot be written; the message names the file and never its directory.</exception>
    internal static void Write(string directory, PostgresTlsIdentity identity, bool replace, CancellationToken ct)
    {
        try
        {
            if (!Directory.Exists(directory))
            {
                if (OperatingSystem.IsWindows())
                {
                    Directory.CreateDirectory(directory);
                }
                else
                {
                    Directory.CreateDirectory(directory, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException or ArgumentException)
        {
            throw new IOException("The output directory cannot be created.", ex);
        }

        Publish(Path.Join(directory, CertificateName), CertificateName, identity.Certificate, replace, ct);
        Publish(Path.Join(directory, KeyName), KeyName, identity.Key, replace, ct);
    }

    private static void Publish(string path, string name, byte[] contents, bool replace, CancellationToken ct)
    {
        try
        {
            SecureFile.WriteAllBytes(path, contents, replace, ct);
        }
        catch (IOException ex)
        {
            // The message of the framework names the full path, which a transcript does not need.
            throw new IOException($"{name} cannot be written.", ex);
        }
    }
}
