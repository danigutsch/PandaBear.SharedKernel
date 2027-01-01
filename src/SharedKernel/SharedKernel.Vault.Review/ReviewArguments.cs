namespace SharedKernel.Vault.Review;

/// <summary>Values of a review.</summary>
/// <param name="Inputs">Vault export files, in order.</param>
/// <param name="Decisions">Decisions file to start from and to save to, or <see langword="null"/>.</param>
/// <param name="Output">File to write the merged vault to, or <see langword="null"/>.</param>
/// <param name="Plaintext">Whether to write unencrypted JSON instead of a password-protected export.</param>
/// <param name="Force">Whether an existing output may be replaced.</param>
public sealed record ReviewArguments(IReadOnlyList<string> Inputs, string? Decisions, string? Output, bool Plaintext, bool Force);
