namespace SharedKernel.Secrets;

/// <summary>What <see cref="AgeIdentityFiles.Restore"/> restores.</summary>
public sealed record RestoreIdentitySettings
{
    /// <summary>Gets the absolute path of the identity file to create. It must not exist.</summary>
    public required string IdentityPath { get; init; }

    /// <summary>Gets the public recipient that the identity must belong to, or <see langword="null"/> to accept any identity.</summary>
    public string? Recipient { get; init; }

    /// <summary>Gets a value indicating whether to read the identity and create the file; without it the operation only previews.</summary>
    public bool Force { get; init; }

    /// <summary>Gets the function that opens the identity text, such as standard input. It is not called for a preview or a refused destination.</summary>
    public required Func<Stream> OpenIdentity { get; init; }
}
