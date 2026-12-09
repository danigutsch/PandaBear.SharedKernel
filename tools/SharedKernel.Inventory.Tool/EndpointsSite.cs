namespace SharedKernel.Inventory.Tool;

/// <summary>A versioned declaration of the network checks of one site, without any credential: certificates, listeners and links, each optional.</summary>
/// <param name="Directory">The directory of the declaration, which its file references are resolved under.</param>
/// <param name="Certificates">The certificate checks, or <see langword="null"/>.</param>
/// <param name="Listeners">The listener checks, or <see langword="null"/>.</param>
/// <param name="Links">The link checks, or <see langword="null"/>.</param>
internal sealed record EndpointsSite(string Directory, EndpointCertificateSection? Certificates, EndpointListenerSection? Listeners, EndpointLinkSection? Links)
{
    /// <summary>Reads and validates the whole declaration before any file it references is read or any request is made.</summary>
    /// <exception cref="FormatException">The declaration is oversized, incomplete, ambiguous or holds an unknown or invalid value.</exception>
    internal static async Task<EndpointsSite> Read(string path, CancellationToken ct)
    {
        var root = await SmokeDeclaration.Root(path, ["version"], ["certificates", "listeners", "links"], ct).ConfigureAwait(false);
        return root.Count == 1
            ? throw new FormatException("Declare at least one of certificates, listeners and links.")
            : new(Path.GetDirectoryName(Path.GetFullPath(path))!,
                root.TryGetValue("certificates", out var certificates) ? EndpointCertificateReader.Read(certificates) : null,
                root.TryGetValue("listeners", out var listeners) ? EndpointListenerReader.Read(listeners) : null,
                root.TryGetValue("links", out var links) ? EndpointLinkReader.Read(links) : null);
    }
}
