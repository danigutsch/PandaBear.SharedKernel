using System.Security.Cryptography;

namespace SharedKernel.Android;

/// <summary>The normalized content of one export file. Disposal overwrites the content.</summary>
public sealed class CapturedExport : IDisposable
{
    private readonly byte[] _content;
    private readonly FileInfo _file;

    /// <summary>Wraps the content that was read from a file.</summary>
    internal CapturedExport(byte[] content, FileInfo file)
    {
        _content = content;
        _file = file;
    }

    /// <summary>Gets the content as UTF-8 JSON.</summary>
    public ReadOnlyMemory<byte> Content => _content;

    /// <summary>Deletes the file that was read. Older exports of the same app stay.</summary>
    /// <exception cref="InvalidOperationException">The file changed since it was read. It is kept.</exception>
    /// <exception cref="IOException">The file cannot be deleted.</exception>
    /// <exception cref="UnauthorizedAccessException">Access is denied.</exception>
    public void DeleteFile()
    {
        FileInfo current = new(_file.FullName);
        if (!current.Exists)
        {
            return;
        }

        if (current.LinkTarget is not null || current.Length != _file.Length || current.LastWriteTimeUtc != _file.LastWriteTimeUtc)
        {
            throw new InvalidOperationException("The export changed after it was read, so it was not deleted. Run the capture again.");
        }

        current.Delete();
    }

    /// <summary>Overwrites the content.</summary>
    public void Dispose() => CryptographicOperations.ZeroMemory(_content);
}
