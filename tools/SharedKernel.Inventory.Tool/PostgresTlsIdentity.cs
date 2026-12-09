using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace SharedKernel.Inventory.Tool;

/// <summary>A freshly minted private key and its self-signed certificate, both as PEM bytes that exist only in memory until they are written.</summary>
internal sealed class PostgresTlsIdentity : IDisposable
{
    private PostgresTlsIdentity(byte[] key, byte[] certificate)
    {
        Key = key;
        Certificate = certificate;
    }

    /// <summary>Gets the PKCS#8 PEM of the private key. It is never printed or logged.</summary>
    internal byte[] Key { get; }

    /// <summary>Gets the PEM of the certificate, which is public.</summary>
    internal byte[] Certificate { get; }

    /// <summary>Wraps PEM bytes that were made elsewhere; the identity zeroes the key when it is disposed.</summary>
    /// <param name="key">The PKCS#8 PEM of the private key.</param>
    /// <param name="certificate">The PEM of the certificate.</param>
    internal static PostgresTlsIdentity Of(byte[] key, byte[] certificate) => new(key, certificate);

    /// <summary>Mints one P-256 key and one self-signed certificate over it, the pair that a primary serves and a standby pins.</summary>
    /// <param name="declaration">The common name, the names and the validity.</param>
    /// <param name="now">The moment that the certificate becomes valid, truncated to whole seconds.</param>
    internal static PostgresTlsIdentity Mint(PostgresTlsDeclaration declaration, DateTimeOffset now)
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var name = new X500DistinguishedName($"CN={declaration.Subject}");
        var request = new CertificateRequest(name, key, HashAlgorithmName.SHA256);
        request.CertificateExtensions.Add(new X509BasicConstraintsExtension(false, false, 0, true));
        request.CertificateExtensions.Add(PostgresTlsNames.Extension(declaration.Names));
        request.CertificateExtensions.Add(new X509SubjectKeyIdentifierExtension(request.PublicKey, false));

        // A positive serial of 127 random bits, with the top bit set below the sign bit so that its length is fixed.
        var serial = RandomNumberGenerator.GetBytes(16);
        serial[0] = (byte)((serial[0] & 0x3F) | 0x40);
        var from = DateTimeOffset.FromUnixTimeSeconds(now.ToUnixTimeSeconds());
        using var certificate = request.Create(name, X509SignatureGenerator.CreateForECDsa(key), from, from.AddDays(declaration.Days), serial);

        var keyPem = Pem("PRIVATE KEY", key.ExportPkcs8PrivateKey());
        return new(keyPem, Pem("CERTIFICATE", certificate.RawData));
    }

    /// <inheritdoc/>
    public void Dispose() => CryptographicOperations.ZeroMemory(Key);

    private static byte[] Pem(string label, byte[] der)
    {
        try
        {
            return System.Text.Encoding.ASCII.GetBytes(PemEncoding.Write(label, der));
        }
        finally
        {
            CryptographicOperations.ZeroMemory(der);
        }
    }
}
