namespace SharedKernel.Backups.Restic;

/// <summary>A file of the scheduled backup and the digest that was approved for it.</summary>
/// <param name="Path">The path below the protected directory. Its name holds the digest, so a new version never replaces one that runs.</param>
/// <param name="Sha256">The SHA-256 in upper-case hexadecimal digits.</param>
internal sealed record ApprovedFile(string Path, string Sha256)
{
    /// <summary>Returns the file of a digest.</summary>
    /// <param name="directory">The protected directory.</param>
    /// <param name="name">The start of the name.</param>
    /// <param name="sha256">The digest.</param>
    /// <param name="extension">The extension with its dot.</param>
    public static ApprovedFile In(string directory, string name, string sha256, string extension)
    {
        var digest = sha256.ToUpperInvariant();
        return new ApprovedFile(WindowsPath.Join(directory, $"{name}.{digest}{extension}"), digest);
    }
}
