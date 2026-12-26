namespace SharedKernel.Workstation;

/// <summary>The protected document with the certificate and the private key of one end of the engine connection.</summary>
/// <param name="Version">Format version; only <c>1</c> is supported.</param>
/// <param name="Role"><c>server</c> or <c>client</c>.</param>
/// <param name="Ca">The certificate of the private authority as PEM.</param>
/// <param name="Certificate">The certificate of this end as PEM.</param>
/// <param name="PrivateKey">The private key of this end as unencrypted PKCS #8 PEM.</param>
internal sealed record EngineIdentityDocument(int Version, string Role, string Ca, string Certificate, string PrivateKey);
