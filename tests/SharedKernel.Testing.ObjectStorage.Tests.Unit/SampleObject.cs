using System.Security.Cryptography;
using SharedKernel.ObjectStorage;

namespace SharedKernel.Testing.ObjectStorage.Tests.Unit;

/// <summary>The object that the write contract tests store.</summary>
internal static class SampleObject
{
    /// <summary>The object key.</summary>
    internal const string Key = "posters/a.bin";

    /// <summary>Gets the object bytes.</summary>
    internal static byte[] Payload => [1, 2, 3, 4];

    /// <summary>Creates a write of the content that declares the length of <see cref="Payload" />.</summary>
    /// <param name="content">The content stream.</param>
    /// <param name="checksum">The optional checksum.</param>
    /// <returns>The write request.</returns>
    internal static ObjectWriteRequest Request(Stream content, string? checksum = null) =>
        new(Key, content, "application/octet-stream", Payload.Length, checksum);

    /// <summary>Computes the checksum of bytes in the form a write request carries it.</summary>
    /// <param name="content">The bytes to hash.</param>
    /// <returns>The checksum.</returns>
    internal static string Checksum(byte[] content) => "sha256:" + Convert.ToHexStringLower(SHA256.HashData(content));

    /// <summary>Creates a stream over bytes.</summary>
    /// <param name="content">The bytes to serve.</param>
    /// <param name="seekable">Whether the stream can seek.</param>
    /// <returns>The stream.</returns>
    internal static Stream Content(byte[] content, bool seekable) => seekable ? new MemoryStream(content) : new NonSeekableStream(content);
}
