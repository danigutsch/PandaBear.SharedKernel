namespace SharedKernel.Inventory.Tool;

/// <summary>A versioned declaration of the secrets hygiene of one site, without any credential or secret value: the stores that must stay encrypted, and the registry reference document.</summary>
/// <param name="Directory">The directory of the declaration, which every relative path is resolved under.</param>
/// <param name="Files">The store search, or <see langword="null"/>.</param>
/// <param name="Document">The registry reference, or <see langword="null"/>.</param>
internal sealed record SecretsHygieneSite(string Directory, SecretsFilesSection? Files, SecretsDocSection? Document)
{
    /// <summary>Reads and validates the whole declaration before any file it references is read.</summary>
    /// <param name="path">The declaration file.</param>
    /// <param name="ct">Cancels the read.</param>
    /// <exception cref="FormatException">The declaration is oversized, incomplete, ambiguous or holds an unknown or invalid value.</exception>
    internal static async Task<SecretsHygieneSite> Read(string path, CancellationToken ct)
    {
        var root = await SmokeDeclaration.Root(path, ["version"], ["files", "document"], ct).ConfigureAwait(false);
        return root.Count == 1
            ? throw new FormatException("Declare at least one of files and document.")
            : new(Path.GetDirectoryName(Path.GetFullPath(path))!,
                root.TryGetValue("files", out var files) ? SecretsFilesReader.Read(files) : null,
                root.TryGetValue("document", out var document) ? SecretsDocReader.Read(document) : null);
    }
}
