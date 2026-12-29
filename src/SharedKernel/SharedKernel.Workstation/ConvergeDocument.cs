using System.Security.Cryptography;

namespace SharedKernel.Workstation;

/// <summary>The document of one section for a run of <see cref="WorkstationConverge"/>. Its text form never has the content.</summary>
public sealed class ConvergeDocument : IDisposable
{
    /// <summary>Creates a document without content, which a plan does not compare.</summary>
    /// <param name="revision">
    /// What names this version of the document, such as the SHA-256 of the encrypted file. It is recorded and printed, so it must not depend on
    /// the decrypted text alone.
    /// </param>
    /// <exception cref="ArgumentException"><paramref name="revision"/> is <see langword="null"/> or blank.</exception>
    public ConvergeDocument(string revision)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(revision);
        Revision = revision;
    }

    /// <summary>Creates a document with its content, for an apply, or for a plan that compares it.</summary>
    /// <param name="revision">What names this version of the document, as for <see cref="ConvergeDocument(string)"/>.</param>
    /// <param name="content">The decrypted JSON text. It is copied; the caller clears its own bytes.</param>
    /// <exception cref="ArgumentException"><paramref name="revision"/> is <see langword="null"/> or blank.</exception>
    public ConvergeDocument(string revision, ReadOnlySpan<byte> content)
        : this(revision)
    {
        // WHY: The garbage collector does not move a pinned array, so no copy of it stays behind.
        Content = GC.AllocateUninitializedArray<byte>(content.Length, pinned: true);
        content.CopyTo(Content);
    }

    /// <summary>Gets what names this version of the document.</summary>
    public string Revision { get; }

    /// <summary>Gets the decrypted JSON text, or <see langword="null"/> when it was not read. Disposal overwrites it.</summary>
    internal byte[]? Content { get; }

    /// <summary>Overwrites the decrypted text.</summary>
    public void Dispose() => CryptographicOperations.ZeroMemory(Content);
}
