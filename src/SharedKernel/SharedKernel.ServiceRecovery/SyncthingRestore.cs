using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Xml;
using SharedKernel.InfrastructureInventory;
using SharedKernel.IO;
using SharedKernel.Results;

namespace SharedKernel.ServiceRecovery;

/// <summary>Verifies a quiesced native Syncthing restore against independently retained device and folder expectations.</summary>
public static class SyncthingRestore
{
    private const int ConfigLimit = 1024 * 1024;
    private const int PemLimit = 64 * 1024;

    /// <summary>Checks the restored TLS key pair, certificate-derived device ID, XML registration and expected folders.</summary>
    /// <param name="directory">A trusted, quiesced restore directory containing config.xml, cert.pem and key.pem.</param>
    /// <param name="expectedDeviceId">The independently known Syncthing device ID in its native form: eight dash-separated groups of seven characters.</param>
    /// <param name="expectedFolders">The expected folder IDs, labels or paths, matched with ordinal case sensitivity.</param>
    /// <param name="cancellationToken">Cancels file reads and verification.</param>
    /// <returns>The number of restored native folder entries, or a diagnostic that omits paths and identities.</returns>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    /// <exception cref="OperationCanceledException">The operation was canceled.</exception>
    public static async Task<Result<int>> Verify(string directory, string expectedDeviceId, IReadOnlyList<string> expectedFolders, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(directory);
        ArgumentNullException.ThrowIfNull(expectedDeviceId);
        ArgumentNullException.ThrowIfNull(expectedFolders);
        cancellationToken.ThrowIfCancellationRequested();
        if (!SyncthingDeviceId.IsValid(expectedDeviceId))
        {
            return Result.Error<int>("The expected device ID is not a native Syncthing device ID: eight groups of seven upper-case base32 characters separated by dashes, with valid check digits.");
        }

        const string failure = "The restored Syncthing files do not establish the declared device and folders.";
        try
        {
            var root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(directory));
            if (!string.Equals(root, FilePaths.ResolveLinks(root), StringComparison.Ordinal) || expectedFolders.Count == 0 || expectedFolders.Any(string.IsNullOrWhiteSpace))
            {
                return Result.Conflict<int>(failure);
            }

            var certificate = await Read(root, "cert.pem", PemLimit, cancellationToken).ConfigureAwait(false);
            var key = await Read(root, "key.pem", PemLimit, cancellationToken).ConfigureAwait(false);
            if (!MatchesPair(certificate, key, expectedDeviceId))
            {
                return Result.Conflict<int>(failure);
            }

            var config = await Read(root, "config.xml", ConfigLimit, cancellationToken).ConfigureAwait(false);
            var folders = RestoredSyncthingConfig.Count(config, expectedDeviceId, expectedFolders);
            return folders is { } count ? Result.Ok(count) : Result.Conflict<int>(failure);
        }
        catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException or InvalidOperationException or ArgumentException or CryptographicException or XmlException)
        {
            return Result.Conflict<int>(failure);
        }
    }

    private static async Task<byte[]> Read(string root, string name, int maximum, CancellationToken cancellationToken)
    {
        var path = RepositoryPath.Parse(name).ResolveUnder(root);
        var length = new FileInfo(path).Length;
        if (length <= 0 || length > maximum)
        {
            throw new InvalidDataException();
        }

        return await BoundedReader.ReadFile(path, maximum, cancellationToken).ConfigureAwait(false) ?? throw new InvalidDataException();
    }

    private static bool MatchesPair(byte[] certificate, byte[] key, string device)
    {
        var privatePem = Encoding.ASCII.GetChars(key);
        try
        {
            var publicPem = Encoding.ASCII.GetString(certificate);
            using var signingCertificate = X509Certificate2.CreateFromPem(publicPem);
            if (!SyncthingDeviceId.MatchesFingerprint(device, signingCertificate.GetCertHash(HashAlgorithmName.SHA256)))
            {
                return false;
            }

            if (signingCertificate.PublicKey.Oid.Value == Ed25519RestoreKey.Algorithm)
            {
                return Ed25519RestoreKey.Matches(privatePem, signingCertificate.GetPublicKey());
            }

            using var pair = X509Certificate2.CreateFromPem(publicPem, privatePem);
            return pair.HasPrivateKey;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(key);
            CryptographicOperations.ZeroMemory(MemoryMarshal.AsBytes(privatePem.AsSpan()));
        }
    }
}
