namespace SharedKernel.Inventory.Tool;

/// <summary>One file of an import source, identified by its path below the source root.</summary>
/// <param name="Relative">The path below the source root, with <c>/</c> separators; this is the file's identity in every answer.</param>
/// <param name="Path">The full path.</param>
/// <param name="Length">The size in bytes.</param>
/// <param name="ModifiedUtc">The last write time, which an upload records as the file's dates.</param>
/// <param name="Checksum">The checksum of the bytes, or empty before the file is hashed.</param>
internal sealed record ImmichSourceFile(string Relative, string Path, long Length, DateTime ModifiedUtc, string Checksum = "");
