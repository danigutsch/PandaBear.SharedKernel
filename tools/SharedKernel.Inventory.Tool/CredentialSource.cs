using SharedKernel.Secrets;

namespace SharedKernel.Inventory.Tool;

/// <summary>Where one referenced credential name takes its value from when the environment does not set it.</summary>
/// <param name="Environment">Another environment variable that holds the value, or <see langword="null"/>.</param>
/// <param name="Secret">A key of an encrypted file, or <see langword="null"/>.</param>
/// <param name="Revision">The revision whose copy of the encrypted file is read instead of the working tree, or <see langword="null"/>.</param>
/// <param name="Optional">Whether a source that holds no value is skipped instead of refused.</param>
internal sealed record CredentialSource(string? Environment, SecretRef? Secret, string? Revision, bool Optional);
