using System.Formats.Tar;

namespace SharedKernel.IO.Tests.Unit;

/// <summary>One entry of a test tar archive: a file with content, or a directory, link or other entry without content.</summary>
/// <param name="Name">The entry path as written to the archive.</param>
/// <param name="Content">The file content, or <see langword="null"/> for an entry without content.</param>
/// <param name="Type">The entry type.</param>
/// <param name="LinkName">The target of a symbolic or hard link.</param>
/// <param name="Executable">Whether the owner may execute a file.</param>
internal sealed record TarEntrySpec(
    string Name,
    string? Content = null,
    TarEntryType Type = TarEntryType.RegularFile,
    string? LinkName = null,
    bool Executable = false);
