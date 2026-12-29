using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using Microsoft.Win32.SafeHandles;
using SharedKernel.InfrastructureInventory;
using SharedKernel.IO;

namespace SharedKernel.Backups.Restic;

/// <summary>Checks that a restored certificate, and with a declared path its private key, belong to a Syncthing device.</summary>
[SupportedOSPlatform("linux")]
internal static class SyncthingProof
{
    private const int MaxPemBytes = 64 * 1024;
    private const UnixFileMode Read = UnixFileMode.UserRead;

    /// <summary>Checks the certificate and the declared private key.</summary>
    /// <param name="stream">The restored certificate.</param>
    /// <param name="directory">The directory of the restore.</param>
    /// <param name="proof">The declaration, which has a device.</param>
    /// <param name="cancellationToken">Cancels the check.</param>
    public static async Task<BackupFinding> Check(Stream stream, string directory, RestoreProofDeclaration proof, CancellationToken cancellationToken)
    {
        var pem = await BoundedReader.ReadToEnd(stream, MaxPemBytes, cancellationToken).ConfigureAwait(false) is { } content ? Encoding.ASCII.GetString(content) : string.Empty;
        using var certificate = Certificate(pem);
        if (certificate is null || !SyncthingDeviceId.MatchesFingerprint(proof.SyncthingDevice!, certificate.GetCertHash(HashAlgorithmName.SHA256)))
        {
            return Found(BackupVerdict.Failed, "The restored file is not the certificate of the declared device.");
        }

        if (proof.SyncthingKey is null)
        {
            return Found(BackupVerdict.Passed, "The restored certificate belongs to the declared device.");
        }

        var (verdict, message) = CheckKey(certificate, pem, directory, proof.SyncthingKey);
        return Found(verdict, message);

        BackupFinding Found(BackupVerdict verdict, string message) => new(proof.Path, verdict, message);
    }

    private static X509Certificate2? Certificate(string pem)
    {
        try
        {
            return X509Certificate2.CreateFromPem(pem);
        }
        catch (CryptographicException)
        {
            return null;
        }
    }

    private static bool HasSupportedKey(X509Certificate2 certificate)
    {
        try
        {
            using var elliptic = certificate.GetECDsaPublicKey();
            using var rsa = certificate.GetRSAPublicKey();
            return elliptic is not null || rsa is not null;
        }
        catch (Exception exception) when (exception is CryptographicException or PlatformNotSupportedException)
        {
            return false;
        }
    }

    private static (BackupVerdict Verdict, string Message) CheckKey(X509Certificate2 certificate, string pem, string directory, string file)
    {
        try
        {
            var path = RepositoryPath.Parse(file).ResolveUnder(directory);
            if (!Path.Exists(path))
            {
                return (BackupVerdict.Failed, "The snapshot does not hold the private key.");
            }

            using var handle = LinuxRegularFile.OpenRead(path);
            if (UnixFileStatus.Read(handle).Mode is not (Read or (Read | UnixFileMode.UserWrite)))
            {
                return (BackupVerdict.Failed, "The restored private key must have mode 0400 or 0600.");
            }

            return RandomAccess.GetLength(handle) switch
            {
                0 or > MaxPemBytes => (BackupVerdict.Failed, "The restored private key is empty or larger than 64 KiB."),

                // WHY: .NET has no Ed25519, which Syncthing can use too. Such a key is neither right nor wrong here.
                _ when !HasSupportedKey(certificate) =>
                    (BackupVerdict.Refused, "The certificate has a key that is neither ECDSA nor RSA, so the private key cannot be checked."),
                var length when IsKeyOf(pem, handle, (int)length) => (BackupVerdict.Passed, "The restored certificate and private key belong to the declared device."),
                _ => (BackupVerdict.Failed, "The restored private key does not belong to the restored certificate."),
            };
        }
        catch (Exception exception) when (exception is IOException or InvalidOperationException or UnauthorizedAccessException)
        {
            return (BackupVerdict.Failed, "The restored private key is not a readable regular file that is reached without links.");
        }
    }

    private static bool IsKeyOf(string pem, SafeFileHandle handle, int length)
    {
        // WHY: A pinned array is never moved, so clearing it leaves no copy of the key behind.
        var bytes = GC.AllocateArray<byte>(length, pinned: true);
        var key = GC.AllocateArray<char>(length, pinned: true);
        try
        {
            var read = 0;
            while (read < length && RandomAccess.Read(handle, bytes.AsSpan(read), read) is > 0 and var count)
            {
                read += count;
            }

            Encoding.ASCII.GetChars(bytes, key);

            // WHY: This reads the key and fails when it is not the private key of the certificate.
            using var pair = X509Certificate2.CreateFromPem(pem, key);
            return pair.HasPrivateKey;
        }
        catch (CryptographicException)
        {
            return false;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(bytes);
            CryptographicOperations.ZeroMemory(MemoryMarshal.AsBytes(key.AsSpan()));
        }
    }
}
