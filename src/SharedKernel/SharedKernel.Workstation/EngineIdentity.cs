using System.Security.Cryptography;
using System.Text;

namespace SharedKernel.Workstation;

/// <summary>
/// The certificate and the private key of one end of the engine connection, with the certificate of the authority that issued both ends.
/// </summary>
public sealed class EngineIdentity
{
    /// <summary>The largest document, in bytes.</summary>
    internal const int MaxDocumentBytes = 32 * 1024;

    private const string CertificateLabel = "CERTIFICATE";

    private EngineIdentity(EngineRole role, IReadOnlyDictionary<string, string> files, string fingerprints)
    {
        Role = role;
        Files = files;
        Fingerprints = fingerprints;
    }

    /// <summary>Gets the end of the connection that the identity is for.</summary>
    public EngineRole Role { get; }

    /// <summary>Gets the PEM texts by the names of their files.</summary>
    internal IReadOnlyDictionary<string, string> Files { get; }

    /// <summary>Gets the digests of the two certificates, which are not secret.</summary>
    internal string Fingerprints { get; }

    /// <summary>
    /// Reads and checks a protected document: <c>version</c> 1, <c>role</c> (<c>server</c> or <c>client</c>), and <c>ca</c>,
    /// <c>certificate</c>, and <c>privateKey</c> with one PEM block each. The private key is unencrypted PKCS #8.
    /// </summary>
    /// <param name="json">The UTF-8 document, at most 32 KiB.</param>
    /// <param name="declaration">The engine, whose client name a client certificate must have.</param>
    /// <param name="role">The end that this host is.</param>
    /// <returns>The identity.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="declaration"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="declaration"/> is invalid.</exception>
    /// <exception cref="InvalidOperationException">The document or a certificate is not valid. The message quotes no content.</exception>
    public static EngineIdentity ParseDocument(ReadOnlySpan<byte> json, EngineDeclaration declaration, EngineRole role)
    {
        ArgumentNullException.ThrowIfNull(declaration);
        DeclarationRules.ThrowIfInvalid(declaration.Problem, nameof(declaration));
        if (json.Length > MaxDocumentBytes)
        {
            throw new InvalidOperationException("The document of the engine identity is larger than 32 KiB.");
        }

        var document = ProtectedDocument.Parse(json, "the engine identity", WorkstationJsonContext.Default.EngineIdentityDocument, static document => document.Version);
        var expected = role == EngineRole.Server ? "server" : "client";
        return document.Role == expected
            ? Create(document.Ca, document.Certificate, document.PrivateKey, role, declaration.ClientName)
            : throw new InvalidOperationException($"The document of the engine identity must have the role {expected} on this host.");
    }

    /// <summary>Returns the file names of an end: the authority, the certificate, and the private key.</summary>
    internal static (string Ca, string Certificate, string PrivateKey) Names(EngineRole role) =>
        role == EngineRole.Server ? ("ca.pem", "server.pem", "server-key.pem") : ("ca.pem", "cert.pem", "key.pem");

    /// <summary>Checks PEM texts and creates the identity.</summary>
    /// <exception cref="InvalidOperationException">A text is not one PEM block of its kind, or a certificate is not valid for this end.</exception>
    internal static EngineIdentity Create(string ca, string certificate, string privateKey, EngineRole role, string clientName)
    {
        var names = Names(role);
        Dictionary<string, string> files = new(StringComparer.Ordinal)
        {
            [names.Ca] = Single(ca, CertificateLabel),
            [names.Certificate] = Single(certificate, CertificateLabel),
            [names.PrivateKey] = Single(privateKey, "PRIVATE KEY"),
        };
        var fingerprints = EngineCertificate.Verify(files[names.Ca], files[names.Certificate], files[names.PrivateKey], role, clientName);
        return new EngineIdentity(role, files, fingerprints);
    }

    /// <summary>Returns the bytes of a file. The caller clears them.</summary>
    internal byte[] Content(string name) => Encoding.ASCII.GetBytes(Files[name]);

    private static string Single(string text, string label)
    {
        var pem = text.Trim();
        return PemEncoding.TryFind(pem, out var fields)
            && fields.Location.GetOffsetAndLength(pem.Length) == (0, pem.Length)
            && pem.AsSpan(fields.Label).SequenceEqual(label)
            ? pem.ReplaceLineEndings("\n") + "\n"
            : throw new InvalidOperationException($"The engine identity must have exactly one PEM block {label} in each place for it.");
    }
}
