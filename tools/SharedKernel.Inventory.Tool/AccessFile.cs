namespace SharedKernel.Inventory.Tool;

/// <summary>The file that a declaration points at, with the directory of the declaration that it is resolved under.</summary>
/// <param name="Directory">The directory of the declaration.</param>
/// <param name="Reference">The path of the file, relative to <paramref name="Directory"/>.</param>
internal sealed record AccessFile(string Directory, string Reference);
