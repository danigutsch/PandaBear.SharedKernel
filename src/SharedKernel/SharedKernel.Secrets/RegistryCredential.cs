namespace SharedKernel.Secrets;

/// <summary>One validated declaration of a credential. It names where the value is stored and never holds the value.</summary>
/// <param name="Key">The top-level name of the value in <paramref name="File"/>.</param>
/// <param name="File">The encrypted YAML or JSON file.</param>
/// <param name="Format">The document format of <paramref name="File"/>.</param>
/// <param name="MaxAgeDays">The most days a value may stay unchanged, or <see langword="null"/> for no limit.</param>
/// <param name="LastChanged">The day the value last changed, or <see langword="null"/> when it is not recorded.</param>
internal sealed record RegistryCredential(string Key, EncryptedFilePath File, SopsFormat Format, int? MaxAgeDays, DateOnly? LastChanged);
