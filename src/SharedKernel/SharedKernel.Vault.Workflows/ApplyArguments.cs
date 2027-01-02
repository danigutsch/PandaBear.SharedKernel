namespace SharedKernel.Vault.Workflows;

/// <summary>Values of an apply.</summary>
/// <param name="Input">Vault export file the catalog was made from.</param>
/// <param name="Catalog">Edited catalog file.</param>
/// <param name="Output">File to write the edited vault to, or <see langword="null"/> for a dry run.</param>
/// <param name="Decisions">Decisions file to read, or <see langword="null"/>.</param>
/// <param name="Plaintext">Whether to write unencrypted JSON instead of a password-protected export.</param>
/// <param name="Force">Whether an existing output may be replaced.</param>
/// <param name="DryRun">Whether to print every change and write nothing.</param>
/// <param name="AllowRemovals">Whether the catalog may remove what the vault holds.</param>
public sealed record ApplyArguments(
    string Input,
    string Catalog,
    string? Output,
    string? Decisions,
    bool Plaintext,
    bool Force,
    bool DryRun,
    bool AllowRemovals);
