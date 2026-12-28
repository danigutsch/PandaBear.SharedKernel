namespace SharedKernel.Cryptography;

/// <summary>Fills a nonce. Production code fills it from the system random number generator; a test pins it to prove the payload layout.</summary>
/// <param name="nonce">The nonce to fill.</param>
internal delegate void NonceSource(Span<byte> nonce);
