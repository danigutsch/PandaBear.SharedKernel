using System.Runtime.Versioning;
using System.Security.Cryptography;
using SharedKernel.IO;

namespace SharedKernel.Backups.Restic;

/// <summary>Compares restored files with their declarations.</summary>
[SupportedOSPlatform("linux")]
internal static class RestoreProof
{
    private const int MaxContentBytes = 16 * 1024 * 1024;

    /// <summary>Returns the arguments of the restore of the declared files.</summary>
    public static IEnumerable<string> Arguments(string snapshot, string root, string destination, IEnumerable<RestoreProofDeclaration> proofs) =>
    [
        "restore", $"{snapshot}:{root}", "--target", destination, "--verify",
        .. proofs.SelectMany(static proof => proof.Files).Distinct(StringComparer.Ordinal).SelectMany(static path => (string[])["--include", "/" + path]),
    ];

    /// <summary>Checks one restored file.</summary>
    /// <param name="directory">The directory of the restore.</param>
    /// <param name="root">The repository root.</param>
    /// <param name="proof">The declaration.</param>
    /// <param name="host">The host.</param>
    /// <param name="cancellationToken">Cancels the check.</param>
    public static async Task<BackupFinding> Check(
        string directory, string root, RestoreProofDeclaration proof, BackupHost host, CancellationToken cancellationToken)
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
                { Content: not null } or { Reader: not null } => await CheckContent(stream, root, proof, host, cancellationToken).ConfigureAwait(false),
                { EqualsFile: not null } => await CheckEquality(stream, root, proof, cancellationToken).ConfigureAwait(false),
                { SyncthingDevice: not null } => await SyncthingProof.Check(stream, directory, proof, cancellationToken).ConfigureAwait(false),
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

    private static async Task<BackupFinding> CheckContent(
        Stream stream, string root, RestoreProofDeclaration proof, BackupHost host, CancellationToken cancellationToken)
    {
        if (await BoundedReader.ReadToEnd(stream, MaxContentBytes, cancellationToken).ConfigureAwait(false) is not { } content)
        {
            return new BackupFinding(proof.Path, BackupVerdict.Failed, "The restored file is larger than 16 MiB, so its content is not checked.");
        }

        if (proof.Reader is not null)
        {
            return await new ApplicationReader(host, root).Check(content, proof, cancellationToken).ConfigureAwait(false);
        }

        var member = proof switch
        {
            { MemberOrigin: not null } => " and has an address of the declared origin at the declared member",
            { MemberEquals: not null } => " and has the declared text at the declared member",
            { Member: not null } => " and has a value at the declared member",
            _ => string.Empty,
        };
        return RestoredContent.Problem(content, proof) is { } problem
            ? new BackupFinding(proof.Path, BackupVerdict.Failed, problem)
            : new BackupFinding(proof.Path, BackupVerdict.Passed, $"The restored file is valid {proof.Content}{member}.");
    }

    private static async Task<BackupFinding> CheckEquality(Stream stream, string root, RestoreProofDeclaration proof, CancellationToken cancellationToken)
    {
        if (await ReadExpected(root, proof.EqualsFile!, cancellationToken).ConfigureAwait(false) is not { } expected)
        {
            return new BackupFinding(proof.Path, BackupVerdict.Refused, $"{proof.EqualsFile} is not a readable file of at most 16 MiB that is reached without links.");
        }

        if (expected.Length == 0)
        {
            return new BackupFinding(proof.Path, BackupVerdict.Refused, $"{proof.EqualsFile} is empty, so the restored file is not compared.");
        }

        var content = await BoundedReader.ReadToEnd(stream, expected.Length, cancellationToken).ConfigureAwait(false);
        if (content is not null && content.AsSpan().SequenceEqual(expected))
        {
            return new BackupFinding(proof.Path, BackupVerdict.Passed, $"The restored file is equal to {proof.EqualsFile}.");
        }

        return proof.EqualsFileRequired == false
            ? new BackupFinding(proof.Path, BackupVerdict.Passed, $"The restored file differs from {proof.EqualsFile}, which the proof allows.")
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
}
