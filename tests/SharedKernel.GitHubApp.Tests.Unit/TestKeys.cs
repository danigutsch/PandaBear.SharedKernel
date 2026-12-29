using System.Security.Cryptography;

namespace SharedKernel.GitHubApp.Tests.Unit;

/// <summary>
/// RSA keys for tests, generated once. The factory exports the texts, because on Windows an <see cref="RSA"/> generates its key at the
/// first use, and tests that share one at that moment can get different keys.
/// </summary>
internal static class TestKeys
{
    private static readonly Lazy<(string Private, string Public)> Key = new(static () =>
    {
        using var key = RSA.Create(2048);
        return (key.ExportPkcs8PrivateKeyPem(), key.ExportSubjectPublicKeyInfoPem());
    });

    /// <summary>Gets a 2048-bit private key as PKCS#8 PEM.</summary>
    public static string PrivatePem => Key.Value.Private;

    /// <summary>Gets the matching public key as PEM.</summary>
    public static string PublicPem => Key.Value.Public;

    /// <summary>Gets the matching public key.</summary>
    public static RSA PublicKey
    {
        get
        {
            var key = RSA.Create();
            key.ImportFromPem(PublicPem);
            return key;
        }
    }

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
