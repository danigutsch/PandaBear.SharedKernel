using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using SharedKernel.Encodings;

namespace SharedKernel.Backups.Restic.Tests.Unit;

/// <summary>A throwaway certificate and the Syncthing device ID that derives from it.</summary>
/// <param name="Pem">The certificate.</param>
/// <param name="Device">The device ID.</param>
internal sealed record TestCertificate(string Pem, string Device)
{
    /// <summary>Creates a certificate with a new key.</summary>
    public static TestCertificate Create()
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        CertificateRequest request = new("CN=device", key, HashAlgorithmName.SHA256);
        using var certificate = request.CreateSelfSigned(DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch.AddYears(100));
        return new TestCertificate(certificate.ExportCertificatePem(), DeviceOf(certificate.GetCertHash(HashAlgorithmName.SHA256)));
    }

    private static string DeviceOf(byte[] fingerprint)
    {
        var digest = Base32.Encode(fingerprint);
        var text = string.Concat(Enumerable.Range(0, 4).Select(index => digest.Substring(index * 13, 13)).Select(static block => block + CheckDigit(block)));
        return string.Join('-', text.Chunk(7).Select(static group => new string(group)));
    }

    private static char CheckDigit(string block)
    {
        var sum = block.Select(static (character, index) => Base32.Alphabet.IndexOf(character, StringComparison.Ordinal) * (1 + (index % 2)))
            .Sum(static addend => (addend / 32) + (addend % 32));
        return Base32.Alphabet[(32 - (sum % 32)) % 32];
    }
}
