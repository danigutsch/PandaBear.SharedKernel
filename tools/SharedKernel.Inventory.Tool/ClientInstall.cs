namespace SharedKernel.Inventory.Tool;

/// <summary>How one client is installed on one platform.</summary>
/// <param name="Channel">The install route, which must be one that the platform has.</param>
/// <param name="Reference">The identifier in that route, such as a package id, or <see langword="null"/>.</param>
internal sealed record ClientInstall(string Channel, string? Reference);
