using System.Security.Cryptography;
using System.Text;
using SharedKernel.IO;

namespace SharedKernel.Secrets;

/// <summary>An owner-only file that proves which content an encrypted file holds, without showing the content.</summary>
internal sealed class ReplaceReceipt
{
    private readonly string _path;
    private readonly byte[] _source;

    private ReplaceReceipt(string path, byte[] source)
    {
        _path = path;
        _source = source;
    }

    /// <summary>Creates the receipt for the content of the settings.</summary>
    /// <exception cref="InvalidOperationException">The settings name no usable file.</exception>
    public static ReplaceReceipt Create(ReplaceSettings settings)
    {
        if (!Path.IsPathFullyQualified(settings.StateDirectory) || settings.ReceiptName.Contains('/', StringComparison.Ordinal) || !RepositoryPath.IsValid(settings.ReceiptName))
        {
            throw new InvalidOperationException("The receipt needs an absolute state directory and a file name.");
        }

        return new ReplaceReceipt(
            RepositoryPath.Parse(settings.ReceiptName).ResolveUnder(settings.StateDirectory),
            SHA256.HashData((settings.ComparedContent ?? settings.Plaintext).Span));
    }

    /// <summary>Reports whether the encrypted bytes were recorded for the content.</summary>
    public async Task<bool> IsRecorded(ReadOnlyMemory<byte> ciphertext, CancellationToken cancellationToken)
    {
        var receipt = Text(ciphertext.Span);
        return File.Exists(_path)
            && await BoundedReader.ReadFile(_path, receipt.Length, cancellationToken).ConfigureAwait(false) is { } recorded
            && recorded.AsSpan().SequenceEqual(receipt);
    }

    /// <summary>Records the encrypted bytes for the content.</summary>
    public void Record(ReadOnlyMemory<byte> ciphertext, CancellationToken cancellationToken)
    {
        var directory = Path.GetDirectoryName(_path)!;
        if (OperatingSystem.IsWindows())
        {
            Directory.CreateDirectory(directory);
        }
        else
        {
            Directory.CreateDirectory(directory, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }

        SecureFile.WriteAllBytes(_path, Text(ciphertext.Span), overwrite: true, cancellationToken);
    }

    /// <summary>Binds the content to the encrypted bytes, so that a file from another machine or another content never counts as current.</summary>
    private byte[] Text(ReadOnlySpan<byte> ciphertext) =>
        Encoding.ASCII.GetBytes(Convert.ToHexStringLower(SHA256.HashData([.. _source, .. SHA256.HashData(ciphertext)])));
}
