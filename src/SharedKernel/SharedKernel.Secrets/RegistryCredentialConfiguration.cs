namespace SharedKernel.Secrets;

/// <summary>One declared credential in <c>.config/sharedkernel-secrets-registry.json</c>.</summary>
/// <param name="Key">The top-level name of the value in its file.</param>
/// <param name="File">The encrypted YAML or JSON file, relative to the root.</param>
/// <param name="MaxAgeDays">The most days a value may stay unchanged, or <see langword="null"/> for no limit.</param>
/// <param name="LastChanged">The day the value last changed, as <c>yyyy-MM-dd</c>, or <see langword="null"/> when it is not recorded.</param>
internal sealed record RegistryCredentialConfiguration(string Key, string File, int? MaxAgeDays = null, string? LastChanged = null);
