using SharedKernel.InputNormalization;
using SharedKernel.Processes;

namespace SharedKernel.Repositories;

/// <summary>Creates a dedicated SSH signing key for an agent.</summary>
public static class SigningKeyProvisioner
{
    /// <summary>The comment of a key when the caller gives none.</summary>
    public const string DefaultComment = "agent-signing";

    private const int MaxCommentLength = 100;

    /// <summary>
    /// Creates an Ed25519 key pair without a passphrase, or checks the pair that is already there. A private key is never
    /// replaced or changed. When only the public half is left, it is renamed and kept, because the signatures that it
    /// verifies still exist. The path must not be a link, and only the user may be able to change its directory.
    /// No program of a checkout around the current directory or the path runs.
    /// </summary>
    /// <param name="path">The fully qualified path of the private key. The public key gets the same path with <c>.pub</c>.</param>
    /// <param name="comment">The comment of the public key: printable text of at most 100 characters that does not start with <c>-</c>.</param>
    /// <param name="output">Receives the path and the public key.</param>
    /// <param name="error">Receives why no key is ready.</param>
    /// <param name="cancellationToken">Cancels the run.</param>
    /// <returns>0 when the pair exists, matches and belongs only to the user, and 2 otherwise, also on Windows, which has no Unix permissions.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
    public static async Task<int> Create(string path, string comment, TextWriter output, TextWriter error, CancellationToken cancellationToken) =>
        await Create(path, comment, SigningHost.Default, null, output, error, cancellationToken).ConfigureAwait(false);

    /// <summary>Creates or checks a key pair with the programs of <paramref name="host"/>, and with another answer to who owns its directory when a test gives one.</summary>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    internal static async Task<int> Create(
        string path, string comment, SigningHost host, Func<string, bool>? ownsDirectory, TextWriter output, TextWriter error, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(comment);
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(error);
        return await SigningRefusal.Report(error, async () =>
        {
            if (OperatingSystem.IsWindows())
            {
                throw new InvalidOperationException("A signing key for an agent needs Unix file permissions.");
            }

            if (!Path.IsPathFullyQualified(path) || Path.EndsInDirectorySeparator(path) || path.Any(char.IsControl))
            {
                throw new ArgumentException("The path of the key must be fully qualified and name a file.");
            }

            if (string.IsNullOrWhiteSpace(comment) || comment.Length > MaxCommentLength || comment.StartsWith('-', StringComparison.Ordinal) || comment.Any(char.IsControl))
            {
                throw new ArgumentException("The comment must be one line of at most 100 characters that does not start with '-'.");
            }

            var pair = new SigningKeyPair(host.RestrictAround(Environment.CurrentDirectory, path), Path.GetFullPath(path), ownsDirectory ?? SigningKeyPair.OwnsDirectory);
            var retained = await pair.CreatePrivateKey(comment, cancellationToken).ConfigureAwait(false);
            if (retained is not null)
            {
                await output.WriteLineAsync($"The public key of the lost private key is now {ControlCharacters.Escape(retained)}.".AsMemory(), cancellationToken).ConfigureAwait(false);
            }

            var publicKey = await pair.ReadPublicKey(cancellationToken).ConfigureAwait(false);
            await output.WriteLineAsync($"Signing key: {ControlCharacters.Escape(path)}".AsMemory(), cancellationToken).ConfigureAwait(false);
            await output.WriteLineAsync(ControlCharacters.Escape(publicKey).AsMemory(), cancellationToken).ConfigureAwait(false);
            await output.WriteLineAsync("The key has no passphrase: whoever can read the file can sign with it.".AsMemory(), cancellationToken).ConfigureAwait(false);
            return ToolExitCodes.Success;
        }, cancellationToken).ConfigureAwait(false);
    }
}
