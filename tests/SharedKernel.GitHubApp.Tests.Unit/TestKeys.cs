using System.Security.Cryptography;

namespace SharedKernel.GitHubApp.Tests.Unit;

/// <summary>RSA keys for tests, generated once.</summary>
internal static class TestKeys
{
    private static readonly Lazy<RSA> Key = new(() => RSA.Create(2048));

    /// <summary>Gets a 2048-bit private key as PKCS#8 PEM.</summary>
    public static string PrivatePem => Key.Value.ExportPkcs8PrivateKeyPem();

    /// <summary>Gets the matching public key as PEM.</summary>
    public static string PublicPem => Key.Value.ExportSubjectPublicKeyInfoPem();

    /// <summary>Gets the matching public key.</summary>
    public static RSA PublicKey => RSA.Create(Key.Value.ExportParameters(includePrivateParameters: false));

    /// <summary>Gets a 1024-bit private key as PKCS#8 PEM.</summary>
    public static string SmallPem
    {
        get
        {
            using var small = RSA.Create(1024);
            return small.ExportPkcs8PrivateKeyPem();
        }
    }
}
