using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Text;
using SharedKernel.IO;

namespace SharedKernel.Repositories;

/// <summary>The files of an Ed25519 key pair and the <c>ssh-keygen</c> calls on them.</summary>
/// <param name="host">Starts <c>ssh-keygen</c>.</param>
/// <param name="path">The fully qualified path of the private key.</param>
[UnsupportedOSPlatform("windows")]
internal sealed class SigningKeyPair(SigningHost host, string path)
{
    private const UnixFileMode OwnerOnly = UnixFileMode.UserRead | UnixFileMode.UserWrite;
    private const int MaxKeyBytes = 16 * 1024;
    private readonly string _directory = Path.GetDirectoryName(path) ?? throw new ArgumentException("The key needs a directory.", nameof(path));

    private string PublicPath => path + ".pub";

    /// <summary>Creates the private key when it is absent.</summary>
    /// <returns>The new name of a public key whose private key was lost, or <see langword="null"/>.</returns>
    /// <exception cref="InvalidOperationException"><c>ssh-keygen</c> failed.</exception>
    /// <exception cref="IOException">The key cannot be written.</exception>
    public async Task<string?> CreatePrivateKey(string comment, CancellationToken cancellationToken)
    {
        if (File.Exists(path))
        {
            return null;
        }

        Directory.CreateDirectory(_directory, OwnerOnly | UnixFileMode.UserExecute);
        var staging = Directory.CreateDirectory(Path.Join(_directory, $".signing-key-{Guid.NewGuid():N}"), OwnerOnly | UnixFileMode.UserExecute);
        try
        {
            var draft = Path.Join(staging.FullName, "key");
            await Keygen(["-q", "-t", "ed25519", "-N", "", "-C", comment, "-f", draft], cancellationToken).ConfigureAwait(false);
            var retained = RetainPublicKey();
            await Publish(draft, cancellationToken).ConfigureAwait(false);
            return retained;
        }
        finally
        {
            staging.Delete(recursive: true);
        }
    }

    /// <summary>Checks the pair, after it derived the public key when that is absent, and returns the public key.</summary>
    /// <exception cref="InvalidOperationException">Others can read the private key, or it is not an Ed25519 key without a passphrase.</exception>
    /// <exception cref="InvalidDataException">The public key belongs to another private key.</exception>
    public async Task<string> ReadPublicKey(CancellationToken cancellationToken)
    {
        if (File.GetUnixFileMode(path) != OwnerOnly)
        {
            throw new InvalidOperationException("The private key exists, but it is not readable and writable by only its owner (mode 0600). Check who could read it before you use it.");
        }

        var derived = await Keygen(["-y", "-P", "", "-f", path], cancellationToken).ConfigureAwait(false);
        await AtomicFile.CreateIfAbsent(
            PublicPath, async (stream, ct) => await stream.WriteAsync(Encoding.UTF8.GetBytes(derived + "\n"), ct).ConfigureAwait(false), cancellationToken).ConfigureAwait(false);
        var saved = await BoundedReader.ReadFile(PublicPath, MaxKeyBytes, cancellationToken).ConfigureAwait(false) ?? [];
        return Fields(derived) is ["ssh-ed25519", var expected, ..] && Fields(Encoding.UTF8.GetString(saved)) is ["ssh-ed25519", var actual, ..] && actual == expected
            ? derived
            : throw new InvalidDataException("The public key file does not match an Ed25519 private key.");
    }

    private static string[] Fields(string key) => key.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);

    private async Task Publish(string draft, CancellationToken cancellationToken)
    {
        var key = await File.ReadAllBytesAsync(draft, cancellationToken).ConfigureAwait(false);
        try
        {
            SecureFile.WriteAllBytes(path, key, overwrite: false, cancellationToken);
        }
        catch (IOException) when (File.Exists(path))
        {
            // WHY: Another run published its key first. That key wins, and the caller checks it.
        }
        finally
        {
            CryptographicOperations.ZeroMemory(key);
        }
    }

    private string? RetainPublicKey()
    {
        if (File.Exists(path) || !File.Exists(PublicPath))
        {
            return null;
        }

        var retained = $"{PublicPath}.previous-{Guid.NewGuid():N}";
        try
        {
            File.Move(PublicPath, retained);
            return retained;
        }
        catch (FileNotFoundException)
        {
            return null;
        }
    }

    private async Task<string> Keygen(string[] arguments, CancellationToken cancellationToken)
    {
        var start = host.Describe("ssh-keygen", _directory, arguments);
        var result = await host.Run(start, ReadOnlyMemory<byte>.Empty, interactive: false, cancellationToken).ConfigureAwait(false);
        return result.ExitCode == 0
            ? Encoding.UTF8.GetString(result.StandardOutput.Span).TrimEnd()
            : throw new InvalidOperationException("ssh-keygen could not create or read the signing key.");
    }
}
