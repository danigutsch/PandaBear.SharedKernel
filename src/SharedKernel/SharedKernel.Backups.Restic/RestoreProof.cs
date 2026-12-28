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
    private const int MaxContentBytes = 16 * 1024 * 1024;
    private const int MaxCertificateBytes = 64 * 1024;

    /// <summary>Returns the arguments of the restore of the declared files.</summary>
    public static IEnumerable<string> Arguments(string snapshot, string root, string destination, IEnumerable<RestoreProofDeclaration> proofs) =>
    [
        "restore", $"{snapshot}:{root}", "--target", destination, "--verify",
        .. proofs.SelectMany(static proof => (string[])["--include", "/" + proof.Path]),
    ];

    /// <summary>Checks one restored file.</summary>
    /// <param name="directory">The directory of the restore.</param>
    /// <param name="root">The repository root.</param>
    /// <param name="proof">The declaration.</param>
    /// <param name="cancellationToken">Cancels the check.</param>
    public static async Task<BackupFinding> Check(string directory, string root, RestoreProofDeclaration proof, CancellationToken cancellationToken)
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

            return proof switch
            {
                { Sha256: not null } => await HasDigest(stream, proof.Sha256, cancellationToken).ConfigureAwait(false)
                    ? Passed("The restored file has the declared SHA-256.")
                    : Failed("The restored file does not have the declared SHA-256."),
                { Content: not null } => await CheckContent(stream, proof, cancellationToken).ConfigureAwait(false),
                { EqualsFile: not null } => await CheckEquality(stream, root, proof, cancellationToken).ConfigureAwait(false),
                { SyncthingDevice: not null } => IsCertificateOf(await BoundedReader.ReadToEnd(stream, MaxCertificateBytes, cancellationToken).ConfigureAwait(false), proof.SyncthingDevice)
                    ? Passed("The restored certificate belongs to the declared device.")
                    : Failed("The restored file is not the certificate of the declared device."),
                _ => Passed("The file was restored."),
            };
        }
        catch (Exception exception) when (exception is IOException or InvalidOperationException or UnauthorizedAccessException)
        {
            return Failed("The restored entry is not a readable regular file that is reached without links.");
        }

        BackupFinding Passed(string message) => new(proof.Path, BackupVerdict.Passed, message);
        BackupFinding Failed(string message) => new(proof.Path, BackupVerdict.Failed, message);
    }

    private static async Task<bool> HasDigest(Stream stream, string sha256, CancellationToken cancellationToken) =>
        Convert.ToHexString(await SHA256.HashDataAsync(stream, cancellationToken).ConfigureAwait(false)).Equals(sha256, StringComparison.OrdinalIgnoreCase);

    private static async Task<BackupFinding> CheckContent(Stream stream, RestoreProofDeclaration proof, CancellationToken cancellationToken) =>
        await BoundedReader.ReadToEnd(stream, MaxContentBytes, cancellationToken).ConfigureAwait(false) switch
        {
            null => new BackupFinding(proof.Path, BackupVerdict.Failed, "The restored file is larger than 16 MiB, so its content is not checked."),
            var content when RestoredContent.IsValid(content, proof.Content!) => new BackupFinding(proof.Path, BackupVerdict.Passed, $"The restored file is valid {proof.Content}."),
            _ => new BackupFinding(proof.Path, BackupVerdict.Failed, $"The restored file is not valid {proof.Content}."),
        };

    private static async Task<BackupFinding> CheckEquality(Stream stream, string root, RestoreProofDeclaration proof, CancellationToken cancellationToken)
    {
        if (await ReadExpected(root, proof.EqualsFile!, cancellationToken).ConfigureAwait(false) is not { } expected)
        {
            return new BackupFinding(proof.Path, BackupVerdict.Refused, $"{proof.EqualsFile} is not a readable file of at most 16 MiB that is reached without links.");
        }

        var content = await BoundedReader.ReadToEnd(stream, expected.Length, cancellationToken).ConfigureAwait(false);
        return content is not null && content.AsSpan().SequenceEqual(expected)
            ? new BackupFinding(proof.Path, BackupVerdict.Passed, $"The restored file is equal to {proof.EqualsFile}.")
            : new BackupFinding(proof.Path, BackupVerdict.Failed, $"The restored file is not equal to {proof.EqualsFile}.");
    }

    /// <summary>Returns the file of the repository that a restored file must equal, or <see langword="null"/> when it cannot be used.</summary>
    private static async Task<byte[]?> ReadExpected(string root, string path, CancellationToken cancellationToken)
    {
        try
        {
            using var stream = new FileStream(LinuxRegularFile.OpenRead(RepositoryPath.Parse(path).ResolveUnder(root)), FileAccess.Read);
            return await BoundedReader.ReadToEnd(stream, MaxContentBytes, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is IOException or InvalidOperationException or UnauthorizedAccessException)
        {
            return null;
        }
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
