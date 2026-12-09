namespace SharedKernel.Inventory.Tool;

/// <summary>A versioned declaration of the image checks of one site, without any credential: pins, a published record and a parity contract, each optional.</summary>
/// <param name="Directory">The directory of the declaration, which its file references are resolved under.</param>
/// <param name="Pins">The pin checks, or <see langword="null"/>.</param>
/// <param name="Published">The repository-relative file that records the published images, or <see langword="null"/>.</param>
/// <param name="Parity">The parity contract, or <see langword="null"/>.</param>
internal sealed record ImagesSite(string Directory, ImagePinsSection? Pins, string? Published, ImageParitySection? Parity)
{
    /// <summary>Reads and validates the whole declaration before any file it references is read or any request is made.</summary>
    /// <exception cref="FormatException">The declaration is oversized, incomplete, ambiguous or holds an unknown or invalid value.</exception>
    internal static async Task<ImagesSite> Read(string path, CancellationToken ct)
    {
        var root = await SmokeDeclaration.Root(path, ["version"], ["pins", "published", "parity"], ct).ConfigureAwait(false);
        return root.Count == 1
            ? throw new FormatException("Declare at least one of pins, published and parity.")
            : new(Path.GetDirectoryName(Path.GetFullPath(path))!,
                root.TryGetValue("pins", out var pins) ? ImagesDeclarationReader.Pins(pins) : null,
                root.TryGetValue("published", out var published) ? ImagesDeclarationReader.Published(published) : null,
                root.TryGetValue("parity", out var parity) ? ImagesDeclarationReader.Parity(parity) : null);
    }
}
