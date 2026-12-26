using System.Runtime.Versioning;

namespace SharedKernel.Workstation;

/// <summary>A file that root installs with the permissions 0644, and what has its name now.</summary>
/// <param name="Path">The absolute path.</param>
/// <param name="Content">The content it should have.</param>
/// <param name="Previous">What has the name now, or <see langword="null"/>.</param>
/// <param name="HasRightAccess">Whether what has the name now belongs to the owner of the system and has the permissions 0644.</param>
internal sealed record SystemFile(string Path, ReadOnlyMemory<byte> Content, InstalledFile? Previous, bool HasRightAccess)
{
    /// <summary>Everyone can read the file, and only its owner can change it.</summary>
    public const UnixFileMode Mode = HomeFileModes.OwnerOnly | UnixFileMode.GroupRead | UnixFileMode.OtherRead;

    /// <summary>Gets whether the present file is copied to <see cref="Backup"/> before it is replaced.</summary>
    public bool KeepsPrevious { get; init; }

    /// <summary>Gets where the present file is kept.</summary>
    public string Backup => Path + ".before-workstation";

    /// <summary>Gets whether nothing is to be done.</summary>
    public bool IsInstalled => HasRightAccess && Previous is not null && Previous.Content.Span.SequenceEqual(Content.Span);

    /// <summary>Gets the part of a plan about the file. The digest is the one that <c>sha256sum</c> prints for the installed file.</summary>
    public string Description => $"install {Path} (SHA-256 {AuthorizedKeysText.Digest(Content.Span)})" + (KeepsPrevious ? $", and keep the present file as {Backup}" : string.Empty);

    /// <summary>Reads what has the name now.</summary>
    /// <param name="systemRoot">The directory that holds the files of the system, whose owner every file must have.</param>
    /// <param name="path">The absolute path.</param>
    /// <param name="content">Returns the content that the file should have from the present one, or from <see langword="null"/>.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <exception cref="InvalidOperationException">The name belongs to a link, a directory, or another entry that is not a regular file.</exception>
    /// <exception cref="IOException">The file cannot be read.</exception>
    [UnsupportedOSPlatform("windows")]
    public static async Task<SystemFile> Read(
        string systemRoot, string path, Func<InstalledFile?, ReadOnlyMemory<byte>> content, CancellationToken cancellationToken)
    {
        var installed = System.IO.Path.Join(systemRoot, path);
        var previous = await InstalledFile.ReadSystem(installed, cancellationToken).ConfigureAwait(false);
        var owner = InstalledFile.Status(systemRoot)?.Owner;
        return new SystemFile(path, content(previous), previous, previous?.Mode == Mode && InstalledFile.Status(installed)?.Owner == owner);
    }
}
