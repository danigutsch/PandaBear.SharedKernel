namespace SharedKernel.Secrets;

/// <summary>What <see cref="AgeIdentityFiles.Check"/> checks.</summary>
public sealed record CheckIdentitySettings
{
    /// <summary>Gets the absolute path of the identity file.</summary>
    public required string IdentityPath { get; init; }

    /// <summary>Gets the public recipients whose identities the file must hold. When empty and without <see cref="RequireSingle"/>, the file's content is not read.</summary>
    public IReadOnlyList<string> Recipients { get; init; } = [];

    /// <summary>Gets a value indicating whether the file must hold exactly one identity. The same identity twice counts as one.</summary>
    public bool RequireSingle { get; init; }
}
