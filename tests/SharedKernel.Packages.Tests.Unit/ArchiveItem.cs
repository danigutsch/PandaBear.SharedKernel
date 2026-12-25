namespace SharedKernel.Packages.Tests.Unit;

/// <summary>One entry of a sample archive: a file, or a symbolic link when it has a link target.</summary>
/// <param name="Name">The entry path as written to the archive.</param>
/// <param name="Content">The file content.</param>
/// <param name="Link">The target of a symbolic link, or <see langword="null"/> for a file.</param>
/// <param name="Executable">Whether the owner may execute the file.</param>
internal sealed record ArchiveItem(string Name, string Content = "", string? Link = null, bool Executable = false);
