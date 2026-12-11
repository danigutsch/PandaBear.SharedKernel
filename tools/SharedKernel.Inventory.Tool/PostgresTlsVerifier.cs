using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;

namespace SharedKernel.Inventory.Tool;

/// <summary>Proves that the two files of a PostgreSQL TLS identity are one identity and still fit what the site declares. Nothing it prints holds key material.</summary>
/// <param name="declaration">What the identity must say about itself.</param>
/// <param name="time">The clock that the validity window is measured by.</param>
internal sealed class PostgresTlsVerifier(PostgresTlsDeclaration declaration, TimeProvider time)
{
    /// <summary>Runs every check in turn and reports each verdict. A half that cannot be read ends the run, because nothing else can then be claimed.</summary>
    /// <param name="directory">The directory that holds <c>server.key</c> and <c>server.crt</c>.</param>
    /// <param name="report">Receives the verdicts.</param>
    /// <param name="ct">Cancels the reads.</param>
    internal async Task Run(string directory, SmokeReport report, CancellationToken ct)
    {
        var key = await Half(directory, PostgresTlsFiles.KeyName, report, ct).ConfigureAwait(false);
        try
        {
            var certificate = await Half(directory, PostgresTlsFiles.CertificateName, report, ct).ConfigureAwait(false);
            if (key is null || certificate is null)
            {
                return;
            }

            await report.Add(KeyMode(directory)).ConfigureAwait(false);
            await Judge(key, certificate, report).ConfigureAwait(false);
        }
        finally
        {
            if (key is not null)
            {
                CryptographicOperations.ZeroMemory(key);
            }
        }
    }

    /// <summary>Judges an identity that is held in memory and has not been written to a directory.</summary>
    internal async Task Judge(byte[] key, byte[] certificate, SmokeReport report)
    {
        using var parsed = Parse(certificate);
        if (parsed is null)
        {
            await report.Add(SmokeVerdict.Fail($"{PostgresTlsFiles.CertificateName} is not a PEM certificate")).ConfigureAwait(false);
            return;
        }

        var matched = PostgresTlsPair.Matches(key, parsed);
        await report.Add(Match(matched)).ConfigureAwait(false);
        if (matched is not true)
        {
            return;
        }

        await report.Add(Window(parsed)).ConfigureAwait(false);
        await report.Add(Names(parsed)).ConfigureAwait(false);
        await report.Add(Pinned(parsed, certificate)).ConfigureAwait(false);
    }

    private static X509Certificate2? Parse(byte[] pem)
    {
        try
        {
            return X509Certificate2.CreateFromPem(Encoding.ASCII.GetString(pem));
        }
        catch (Exception ex) when (ex is CryptographicException or ArgumentException)
        {
            return null;
        }
    }

    private static SmokeVerdict Match(bool? matched) => matched switch
    {
        true => SmokeVerdict.Pass("TLS pair consistent: the certificate's public key is the private key's"),
        false => SmokeVerdict.Fail("TLS pair mismatch: the certificate's public key is not the private key's; the two files are not from the same mint, so mint both halves again"),
        _ => SmokeVerdict.Fail($"{PostgresTlsFiles.KeyName} is not an unencrypted EC or RSA private key in PEM")
    };

    private SmokeVerdict Window(X509Certificate2 certificate)
    {
        var now = time.GetUtcNow();
        var from = new DateTimeOffset(certificate.NotBefore.ToUniversalTime());
        var to = new DateTimeOffset(certificate.NotAfter.ToUniversalTime());
        var dates = $"valid {from:yyyy-MM-dd} to {to:yyyy-MM-dd}";
        if (now < from)
        {
            return SmokeVerdict.Fail($"the certificate is not valid yet ({dates})");
        }

        return now > to ? SmokeVerdict.Fail($"the certificate has expired ({dates})") : SmokeVerdict.Pass($"the certificate is inside its validity window ({dates})");
    }

    private SmokeVerdict Names(X509Certificate2 certificate)
    {
        var missing = PostgresTlsNames.Missing(certificate, declaration.Names);
        return missing.Count == 0
            ? SmokeVerdict.Pass($"the certificate covers {string.Join(", ", declaration.Names)}")
            : SmokeVerdict.Fail($"the certificate does not cover {string.Join(", ", missing)}; a client with sslmode=verify-full would refuse it");
    }

    private static SmokeVerdict Pinned(X509Certificate2 certificate, byte[] pem)
    {
        if (PostgresTlsSignature.Verifies(certificate) is not true)
        {
            return SmokeVerdict.Fail("the certificate is not self-signed by its own key, or its signature is damaged, so a standby cannot pin it");
        }

        using var trust = EndpointTrust.Open(pem);
        return trust.Untrusted(certificate, []) is { } why
            ? SmokeVerdict.Fail($"the certificate is not a self-signed identity that a standby can pin ({why})")
            : SmokeVerdict.Pass($"the certificate is self-signed and can be pinned, SHA-256 {Convert.ToHexString(certificate.GetCertHash(HashAlgorithmName.SHA256))}");
    }

    private static SmokeVerdict KeyMode(string directory)
    {
        if (OperatingSystem.IsWindows())
        {
            return SmokeVerdict.Pass($"{PostgresTlsFiles.KeyName} permissions are not checked on this platform");
        }

        var others = UnixFileMode.GroupRead | UnixFileMode.GroupWrite | UnixFileMode.GroupExecute | UnixFileMode.OtherRead | UnixFileMode.OtherWrite | UnixFileMode.OtherExecute;
        return (File.GetUnixFileMode(Path.Join(directory, PostgresTlsFiles.KeyName)) & others) == 0
            ? SmokeVerdict.Pass($"{PostgresTlsFiles.KeyName} is readable by its owner only")
            : SmokeVerdict.Fail($"{PostgresTlsFiles.KeyName} is accessible to its group or to others; restrict it to its owner (PostgreSQL refuses such a key)");
    }

    private static async Task<byte[]?> Half(string directory, string name, SmokeReport report, CancellationToken ct)
    {
        try
        {
            var bytes = await EndpointFiles.Read(directory, name, ct).ConfigureAwait(false);
            if (bytes.Length > 0)
            {
                return bytes;
            }

            await report.Add(SmokeVerdict.Fail($"half-entered TLS pair: {name} is empty; mint BOTH halves before rotating")).ConfigureAwait(false);
        }
        catch (IOException ex)
        {
            await report.Add(SmokeVerdict.Fail($"half-entered TLS pair: {name} missing or unreadable ({ex.Message}); mint BOTH halves before rotating")).ConfigureAwait(false);
        }

        return null;
    }
}
