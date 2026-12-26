using System.Text;
using SharedKernel.InputNormalization;
using SharedKernel.IO;
using SharedKernel.Processes;

namespace SharedKernel.Repositories.GitHub;

/// <summary>
/// The <see href="https://github.com/web-flow.gpg">public GPG keys</see> that GitHub signs commits with that are made on its
/// website, such as merges. Git can check those signatures when the keys are in the keyring. Their validity is unknown until
/// the owner of the keyring certifies the key: <c>git log --format=%G?</c> then shows <c>G</c> instead of <c>U</c>, and
/// <c>git verify-commit</c> succeeds also with a <c>gpg.minTrustLevel</c>.
/// </summary>
public static class GitHubWebFlowKey
{
    /// <summary>The full fingerprint of the current key.</summary>
    public const string Fingerprint = "968479A1AFF927E37D1A566BB5690EEEBB952194";

    private const string OlderFingerprint = "5DE3E0509C47EA3CF04A42D34AEE18F83AFDEB23";
    private const string CertifyCommand = "gpg --quick-lsign-key " + Fingerprint;
    private const int MaxKeyBytes = 256 * 1024;
    private static readonly char[] LineBreaks = ['\r', '\n'];

    /// <summary>
    /// Checks that a file holds the key with <see cref="Fingerprint"/> and besides it at most the older web-flow key, whose
    /// fingerprint is pinned, too, and that the keyring has the current key with a certification. With
    /// <paramref name="apply"/> it imports the file when the current key is missing. It never certifies a key, because that
    /// decision needs the owner of the keyring, and writes the command for it instead. A preview runs <c>gpg</c> to read the
    /// file and the keyring. No program of a checkout around the current directory or the file runs.
    /// </summary>
    /// <param name="path">The path of the key file, armored or binary.</param>
    /// <param name="apply">Whether to import the file. Otherwise nothing is imported.</param>
    /// <param name="output">Receives the state of the key and the command that certifies it.</param>
    /// <param name="error">Receives why the run was refused.</param>
    /// <param name="cancellationToken">Cancels the run.</param>
    /// <returns>0 when the keyring has the key with a certification, 1 when the import or the certification is missing, and 2 when the run was refused.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
    public static async Task<int> Import(string path, bool apply, TextWriter output, TextWriter error, CancellationToken cancellationToken) =>
        await Import(path, SigningHost.Default, apply, output, error, cancellationToken).ConfigureAwait(false);

    /// <summary>Checks or imports the key with the <c>gpg</c> of <paramref name="host"/>.</summary>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    internal static async Task<int> Import(
        string path, SigningHost host, bool apply, TextWriter output, TextWriter error, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(error);
        return await SigningRefusal.Report(error, async () =>
        {
            host = host.RestrictAround(Environment.CurrentDirectory, path);
            var file = await BoundedReader.ReadFile(path, MaxKeyBytes, cancellationToken).ConfigureAwait(false)
                ?? throw new InvalidDataException("The key file is too large.");
            var shown = await Gpg(host, ["--show-keys", "--with-colons"], file, cancellationToken).ConfigureAwait(false);
            if (shown.ExitCode != 0 || !HoldsOnlyPinnedKeys(Text(shown)))
            {
                throw new InvalidDataException($"The file must hold the public key {Fingerprint} and no other one than the older {OlderFingerprint}. Nothing was imported.");
            }

            var (exitCode, message) = await Converge(host, file, apply, cancellationToken).ConfigureAwait(false);
            await output.WriteLineAsync(ControlCharacters.Escape(message).AsMemory(), cancellationToken).ConfigureAwait(false);
            return exitCode;
        }, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Returns whether <c>gpg --with-colons</c> output lists the current key, no primary key that is not pinned, and no
    /// secret key.
    /// </summary>
    internal static bool HoldsOnlyPinnedKeys(string colonOutput)
    {
        var records = colonOutput.Split(LineBreaks, StringSplitOptions.RemoveEmptyEntries).Select(static line => line.Split(':')).ToArray();
        var fingerprints = records.Index()
            .Where(static record => record.Item[0] == "pub")
            .Select(record => records.Skip(record.Index + 1)
                .TakeWhile(static next => next[0] != "pub")
                .FirstOrDefault(static next => next[0] == "fpr")?.ElementAtOrDefault(9))
            .ToArray();
        return fingerprints.Contains(Fingerprint, StringComparer.Ordinal)
            && Array.TrueForAll(fingerprints, static fingerprint => fingerprint is Fingerprint or OlderFingerprint)
            && !Array.Exists(records, static record => record[0] is "sec" or "ssb");
    }

    private static async Task<(int ExitCode, string Message)> Converge(SigningHost host, byte[] file, bool apply, CancellationToken cancellationToken)
    {
        var listed = await Gpg(host, ["--list-keys", "--with-colons", Fingerprint], ReadOnlyMemory<byte>.Empty, cancellationToken).ConfigureAwait(false);
        if (listed.ExitCode == 0)
        {
            var primary = Text(listed).Split(LineBreaks, StringSplitOptions.RemoveEmptyEntries).FirstOrDefault(static line => line.StartsWith("pub:", StringComparison.Ordinal));
            return primary?.Split(':')[1] switch
            {
                "f" or "u" => (ToolExitCodes.Success, "The keyring has the GitHub web-flow key with a certification."),
                "d" or "e" or "i" or "r" => throw new InvalidOperationException("The GitHub web-flow key in the keyring is disabled, expired, invalid or revoked."),
                _ => (ToolExitCodes.Failed, $"The keyring has the GitHub web-flow key without a certification. To certify it, run: {CertifyCommand}"),
            };
        }

        if (!apply)
        {
            return (ToolExitCodes.Failed, "preview: Import the GitHub web-flow key, which the keyring does not have.");
        }

        var imported = await Gpg(host, ["--import"], file, cancellationToken).ConfigureAwait(false);
        return imported.ExitCode == 0
            ? (ToolExitCodes.Failed, $"Imported the GitHub web-flow key. To certify it, run: {CertifyCommand}")
            : throw new InvalidOperationException("gpg could not import the GitHub web-flow key.");
    }

    private static async Task<CapturedProcessOutput> Gpg(SigningHost host, string[] arguments, ReadOnlyMemory<byte> input, CancellationToken cancellationToken)
    {
        var start = host.Describe("gpg", Path.GetTempPath(), ["--batch", "--no-tty", .. arguments]);
        return await host.Run(start, input, interactive: false, cancellationToken).ConfigureAwait(false);
    }

    private static string Text(CapturedProcessOutput output) => Encoding.UTF8.GetString(output.StandardOutput.Span);
}
