using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Text;
using SharedKernel.IO;

namespace SharedKernel.Secrets;

/// <summary>
/// An owner-only file that proves which content an encrypted file holds. It is an HMAC with a random key of the same directory, so a receipt alone
/// confirms no guess of the content.
/// </summary>
internal sealed class ReplaceReceipt
{
    private const string KeyName = ".receipt-key";
    private const int KeyBytes = 32;

    private readonly string _directory;
    private readonly string _path;
    private readonly byte[] _content;

    private ReplaceReceipt(string directory, string path, byte[] content)
    {
        _directory = directory;
        _path = path;
        _content = content;
    }

    /// <summary>Creates the receipt for the content of the settings.</summary>
    /// <param name="root">The root of the encrypted files.</param>
    /// <param name="settings">The content, the state directory and the name of the receipt.</param>
    /// <exception cref="InvalidOperationException">The settings name no usable file, or the state directory is not private or lies below a root.</exception>
    /// <exception cref="IOException">The state directory cannot be examined.</exception>
    public static ReplaceReceipt Create(string root, ReplaceSettings settings)
    {
        if (!Path.IsPathFullyQualified(settings.StateDirectory) || settings.ReceiptName.Contains('/', StringComparison.Ordinal) || !RepositoryPath.IsValid(settings.ReceiptName)
            || settings.ReceiptName.Equals(KeyName, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("The receipt needs an absolute state directory and a file name.");
        }

        var directory = Path.TrimEndingDirectorySeparator(FilePaths.ResolveLinks(settings.StateDirectory));
        if (IsWithin(directory, root) || IsWithin(directory, RulesLocation.Resolve(root, settings.RulesRoot)))
        {
            throw new InvalidOperationException("The state directory must lie outside the root of the encrypted files and the root of the rules.");
        }

        RequirePrivate(directory);
        if (settings.Apply)
        {
            LeftoverKeys.Remove(directory, KeyName);
        }

        return new ReplaceReceipt(
            directory,
            RepositoryPath.Parse(settings.ReceiptName).ResolveUnder(directory),
            SHA256.HashData((settings.ComparedContent ?? settings.Plaintext).Span));
    }

    /// <summary>Reports whether the encrypted bytes were recorded for the content with the key of the directory.</summary>
    /// <exception cref="InvalidOperationException">The key is not usable.</exception>
    /// <exception cref="IOException">The receipt or its key cannot be read.</exception>
    public async Task<bool> IsRecorded(ReadOnlyMemory<byte> ciphertext, CancellationToken cancellationToken)
    {
        if (!File.Exists(_path) || await ReadKey(cancellationToken).ConfigureAwait(false) is not { } key)
        {
            return false;
        }

        var receipt = Text(key, ciphertext.Span);
        return await BoundedReader.ReadFile(_path, receipt.Length, cancellationToken).ConfigureAwait(false) is { } recorded
            && CryptographicOperations.FixedTimeEquals(recorded, receipt);
    }

    /// <summary>Records the encrypted bytes for the content. The first receipt of the directory creates its key.</summary>
    /// <exception cref="InvalidOperationException">The directory is not private, or the key is not usable.</exception>
    /// <exception cref="IOException">The receipt or its key cannot be written.</exception>
    public async Task Record(ReadOnlyMemory<byte> ciphertext, CancellationToken cancellationToken)
    {
        if (OperatingSystem.IsWindows())
        {
            Directory.CreateDirectory(_directory);
        }
        else
        {
            Directory.CreateDirectory(_directory, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }

        RequirePrivate(_directory);
        var key = await ReadKey(cancellationToken).ConfigureAwait(false) ?? await CreateKey(cancellationToken).ConfigureAwait(false);
        SecureFile.WriteAllBytes(_path, Text(key, ciphertext.Span), overwrite: true, cancellationToken);
    }

    private static void RequirePrivate(string directory)
    {
        if (!OperatingSystem.IsWindows() && IdentityLocation.DirectoryProblem(directory) is { } problem)
        {
            throw new InvalidOperationException($"The state directory cannot be used. {problem}");
        }
    }

    private static bool IsWithin(string directory, string root)
    {
        var relative = Path.GetRelativePath(FilePaths.ResolveLinks(root), directory);
        return !Path.IsPathRooted(relative) && relative.Split(Path.DirectorySeparatorChar)[0] != "..";
    }

    [UnsupportedOSPlatform("windows")]
    private static void RequirePrivateKey(string path)
    {
        if (IdentityLocation.Status(path) is { } status && IdentityLocation.FileProblem(path, status) is { } problem)
        {
            throw new InvalidOperationException($"The key of the receipts cannot be used. {problem}");
        }
    }

    private async Task<byte[]> CreateKey(CancellationToken cancellationToken)
    {
        var key = RandomNumberGenerator.GetBytes(KeyBytes);
        return SecureFile.TryCreate(KeyPath(), key, cancellationToken)
            ? key
            : await ReadKey(cancellationToken).ConfigureAwait(false) ?? throw new IOException("The key of the receipts disappeared while the operation ran.");
    }

    private async Task<byte[]?> ReadKey(CancellationToken cancellationToken)
    {
        var path = KeyPath();
        if (!OperatingSystem.IsWindows())
        {
            RequirePrivateKey(path);
        }

        if (!File.Exists(path))
        {
            return null;
        }

        return await BoundedReader.ReadFile(path, KeyBytes, cancellationToken).ConfigureAwait(false) is { Length: KeyBytes } key
            ? key
            : throw new InvalidOperationException($"{path}: is not a key of {KeyBytes} bytes. Delete it to encrypt every file once more with a new key.");
    }

    private string KeyPath() => Path.Join(_directory, KeyName);

    /// <summary>Binds the content to the encrypted bytes, so that a file from another machine or another content never counts as current.</summary>
    private byte[] Text(byte[] key, ReadOnlySpan<byte> ciphertext) =>
        Encoding.ASCII.GetBytes(Convert.ToHexStringLower(HMACSHA256.HashData(key, (byte[])[.. _content, .. SHA256.HashData(ciphertext)])));
}
