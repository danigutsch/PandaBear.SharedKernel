namespace SharedKernel.InfrastructureInventory;

/// <summary>A digest-pinned native YAML blueprint resolved relative to the site.</summary>
/// <param name="Path">Path relative to the site file.</param>
/// <param name="Sha256">Expected SHA-256 digest of the original bytes.</param>
public sealed record AuthentikBlueprint(string Path, string Sha256);
