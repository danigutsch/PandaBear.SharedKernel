using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Text;
using SharedKernel.IO;

namespace SharedKernel.Repositories;

/// <summary>The files of an Ed25519 key pair and the <c>ssh-keygen</c> calls on them.</summary>
/// <param name="host">Starts <c>ssh-keygen</c>.</param>
/// <param name="path">The fully qualified path of the private key.</param>
/// <param name="ownsDirectory">Returns whether the user owns a directory.</param>
internal sealed class SigningKeyPair(SigningHost host, string path, Func<string, bool> ownsDirectory)
{
    private const UnixFileMode OwnerOnly = UnixFileMode.UserRead | UnixFileMode.UserWrite;
    private const int MaxKeyBytes = 16 * 1024;
    private readonly string _directory = Path.GetDirectoryName(path) ?? throw new ArgumentException("The key needs a directory.", nameof(path));

    private string PublicPath => path + ".pub";

    /// <summary>Creates the private key when it is absent, in a directory that only the user can change.</summary>
    /// <returns>The new name of a public key whose private key was lost, or <see langword="null"/>.</returns>
    /// <exception cref="InvalidOperationException">
    /// The path names a link or a directory, someone else can change the directory of the key, or <c>ssh-keygen</c> failed.
    /// </exception>
    /// <exception cref="IOException">The key cannot be written.</exception>
    public async Task<string?> CreatePrivateKey(string comment, CancellationToken cancellationToken)
    {
        if (new FileInfo(path).LinkTarget is not null || Directory.Exists(path))
        {
            throw NotRegular();
        }

        CreateDirectory(_directory);
        RequireOwnDirectory();
        if (File.Exists(path))
        {
            return null;
        }

        var staging = Path.Join(_directory, $".signing-key-{Guid.NewGuid():N}");
        CreatePrivateDirectory(staging);
        try
        {
            var draft = Path.Join(staging, "key");
            await Keygen(["-q", "-t", "ed25519", "-N", "", "-C", comment, "-f", draft], cancellationToken).ConfigureAwait(false);
            var retained = RetainPublicKey();
            await PublishUnlessPresent(draft, cancellationToken).ConfigureAwait(false);
            return retained;
        }
        finally
        {
            Directory.Delete(staging, recursive: true);
        }
    }

    /// <summary>
    /// Returns whether the user owns a directory, or the directory that a link leads to. Windows reads the owner from the
    /// access control list instead, so it does not call this.
    /// </summary>
    /// <exception cref="IOException">The owner of the directory cannot be read.</exception>
    public static bool OwnsDirectory(string directory) => OperatingSystem.IsWindows() || OwnsUnixDirectory(directory);

    [UnsupportedOSPlatform("windows")]
    private static bool OwnsUnixDirectory(string directory) =>
        OperatingSystem.IsLinux() ? LinuxDirectory.IsOwnedByCurrentUser(FilePaths.ResolveLinks(directory)) : AcceptsItsOwnMode(directory);

    /// <summary>Checks the pair, after it derived the public key when that is absent, and returns the public key.</summary>
    /// <exception cref="InvalidOperationException">
    /// The private key is not a regular file of the user, others can read it, or it is not an Ed25519 key without a passphrase.
    /// </exception>
    /// <exception cref="InvalidDataException">The public key belongs to another private key.</exception>
    public async Task<string> ReadPublicKey(CancellationToken cancellationToken)
    {
        RequirePrivateFile();
        var derived = await Keygen(["-y", "-P", "", "-f", path], cancellationToken).ConfigureAwait(false);
        await AtomicFile.CreateIfAbsent(
            PublicPath, async (stream, ct) => await stream.WriteAsync(Encoding.UTF8.GetBytes(derived + "\n"), ct).ConfigureAwait(false), cancellationToken).ConfigureAwait(false);
        var saved = await BoundedReader.ReadFile(PublicPath, MaxKeyBytes, cancellationToken).ConfigureAwait(false) ?? [];
        return Fields(derived) is ["ssh-ed25519", var expected, ..] && Fields(Encoding.UTF8.GetString(saved)) is ["ssh-ed25519", var actual, ..] && actual == expected
            ? derived
            : throw new InvalidDataException("The public key file does not match an Ed25519 private key.");
    }

    private static InvalidOperationException NotRegular() =>
        new("The private key must be a regular file that belongs to you, not a link or a file with another name.");

    private static void CreateDirectory(string directory)
    {
        if (OperatingSystem.IsWindows())
        {
            Directory.CreateDirectory(directory);
            return;
        }

        Directory.CreateDirectory(directory, OwnerOnly | UnixFileMode.UserExecute);
    }

    /// <summary>Creates the directory in which <c>ssh-keygen</c> writes the new key, closed to other accounts.</summary>
    private static void CreatePrivateDirectory(string directory)
    {
        if (OperatingSystem.IsWindows())
        {
            SigningKeyWindowsAccess.CreatePrivateDirectory(directory);
            return;
        }

        Directory.CreateDirectory(directory, OwnerOnly | UnixFileMode.UserExecute);
    }

    private void RequirePrivateFile()
    {
        if (OperatingSystem.IsWindows())
        {
            SigningKeyWindowsAccess.RequirePrivateFile(path);
            return;
        }

        if (File.GetUnixFileMode(path) != OwnerOnly)
        {
            throw new InvalidOperationException("The private key exists, but it is not readable and writable by only its owner (mode 0600). Check who could read it before you use it.");
        }

        RequireOwnFile();
    }

    [UnsupportedOSPlatform("windows")]
    private void RequireOwnFile()
    {
        if (!OperatingSystem.IsLinux())
        {
            RequireOwner(path, AcceptsItsOwnMode(path));
            return;
        }

        try
        {
            LinuxRegularFile.OpenRead(path, requireOwnerOnly: true).Dispose();
        }
        catch (IOException)
        {
            throw NotRegular();
        }
    }

    private void RequireOwnDirectory()
    {
        if (OperatingSystem.IsWindows())
        {
            SigningKeyWindowsAccess.RequireTrustedDirectory(_directory);
            return;
        }

        if ((UnixFileStatus.ReadPath(FilePaths.ResolveLinks(_directory)).SharedMode & (UnixFileMode.GroupWrite | UnixFileMode.OtherWrite)) != 0)
        {
            throw new InvalidOperationException("The group or others can write to the directory of the private key, so they could replace it. Use a directory of your own.");
        }

        RequireOwner(_directory, ownsDirectory(_directory));
    }

    private static void RequireOwner(string entry, bool isOwned)
    {
        if (!isOwned)
        {
            throw new InvalidOperationException($"{entry} does not belong to you.");
        }
    }

    /// <summary>
    /// Sets the mode that the entry already has, which the system allows only to its owner and to root. It stands in where no
    /// API tells the owner.
    /// </summary>
    [UnsupportedOSPlatform("windows")]
    private static bool AcceptsItsOwnMode(string entry)
    {
        try
        {
            File.SetUnixFileMode(entry, File.GetUnixFileMode(entry));
            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    private static string[] Fields(string key) => key.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);

    /// <summary>Publishes the new key, unless another run published its key first. That key wins, and the caller checks it.</summary>
    private async Task PublishUnlessPresent(string draft, CancellationToken cancellationToken)
    {
        if (OperatingSystem.IsWindows())
        {
            MoveUnlessPresent(draft);
            return;
        }

        var key = await File.ReadAllBytesAsync(draft, cancellationToken).ConfigureAwait(false);
        try
        {
            SecureFile.WriteAllBytes(path, key, overwrite: false, cancellationToken);
        }
        catch (IOException) when (File.Exists(path))
        {
            return;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(key);
        }
    }

    /// <summary>A move within a volume keeps the access control list that the draft got in its private directory.</summary>
    private void MoveUnlessPresent(string draft)
    {
        try
        {
            File.Move(draft, path, overwrite: false);
        }
        catch (IOException) when (File.Exists(path))
        {
            // Another run published its key first. That key wins, and the caller checks it.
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
