namespace SharedKernel.Inventory.Tool;

/// <summary>One HTTP answer of a registry, reduced to what the digest read uses.</summary>
/// <param name="Status">The HTTP status.</param>
/// <param name="Challenge">The <c>WWW-Authenticate</c> header, or an empty string.</param>
/// <param name="Digest">The <c>Docker-Content-Digest</c> header, or an empty string.</param>
/// <param name="ETag">The <c>ETag</c> header, or an empty string.</param>
/// <param name="Body">The bounded body, or <see langword="null"/> when it was larger than the limit or not asked for.</param>
internal sealed record RegistryReply(int Status, string Challenge, string Digest, string ETag, byte[]? Body);
