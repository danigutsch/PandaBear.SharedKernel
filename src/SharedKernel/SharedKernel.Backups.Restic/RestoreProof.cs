using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using SharedKernel.InfrastructureInventory;
using SharedKernel.IO;

namespace SharedKernel.Backups.Restic;

/// <summary>Compares restored files with their declarations.</summary>
[SupportedOSPlatform("linux")]
internal static class RestoreProof
{
    private const int MaxCertificateBytes = 64 * 1024;

    /// <summary>Returns the arguments of the restore of the declared files.</summary>
    public static IEnumerable<string> Arguments(string snapshot, string root, string destination, IEnumerable<RestoreProofDeclaration> proofs) =>
    [
        "restore", $"{snapshot}:{root}", "--target", destination, "--verify",
        .. proofs.SelectMany(static proof => (string[])["--include", "/" + proof.Path]),
    ];

    /// <summary>Checks one restored file.</summary>
    /// <param name="directory">The directory of the restore.</param>
    /// <param name="proof">The declaration.</param>
    /// <param name="cancellationToken">Cancels the check.</param>
    public static async Task<BackupFinding> Check(string directory, RestoreProofDeclaration proof, CancellationToken cancellationToken)
    {
        try
        {
            // WHY: A link in the backup could lead to a file of this machine, which would then stand in for the restored one.
            var path = RepositoryPath.Parse(proof.Path).ResolveUnder(directory);
            if (!Path.Exists(path))
            {
                return Failed("The snapshot does not hold the file.");
            }

            using var stream = new FileStream(LinuxRegularFile.OpenRead(path), FileAccess.Read);
            if (stream.Length == 0)
            {
                return Failed("The restored file is empty.");
            }

            if (proof.Sha256 is not null)
            {
                var digest = Convert.ToHexString(await SHA256.HashDataAsync(stream, cancellationToken).ConfigureAwait(false));
                return digest.Equals(proof.Sha256, StringComparison.OrdinalIgnoreCase)
                    ? Passed("The restored file has the declared SHA-256.")
                    : Failed("The restored file does not have the declared SHA-256.");
            }

            return proof.SyncthingDevice is null
                ? Passed("The file was restored.")
                : IsCertificateOf(await BoundedReader.ReadToEnd(stream, MaxCertificateBytes, cancellationToken).ConfigureAwait(false), proof.SyncthingDevice)
                    ? Passed("The restored certificate belongs to the declared device.")
                    : Failed("The restored file is not the certificate of the declared device.");
        }
        catch (Exception exception) when (exception is IOException or InvalidOperationException or UnauthorizedAccessException)
        {
            return Failed("The restored entry is not a readable regular file that is reached without links.");
        }

        BackupFinding Passed(string message) => new(proof.Path, BackupVerdict.Passed, message);
        BackupFinding Failed(string message) => new(proof.Path, BackupVerdict.Failed, message);
    }

    private static bool IsCertificateOf(byte[]? pem, string device)
    {
        if (pem is null)
        {
            return false;
        }

        try
        {
            using var certificate = X509Certificate2.CreateFromPem(Encoding.ASCII.GetString(pem));
            return SyncthingDeviceId.MatchesFingerprint(device, certificate.GetCertHash(HashAlgorithmName.SHA256));
        }
        catch (CryptographicException)
        {
            return false;
        }
    }
}
