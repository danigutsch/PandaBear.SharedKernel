namespace SharedKernel.Workstation;

/// <summary>A system file that the SSH listener needs, and what has its name now.</summary>
/// <param name="Path">The absolute path.</param>
/// <param name="Content">The content it should have.</param>
/// <param name="Previous">What has the name now, or <see langword="null"/>.</param>
internal sealed record SshSystemFile(string Path, ReadOnlyMemory<byte> Content, InstalledFile? Previous)
{
    /// <summary>Gets where the file of another program is kept. OpenSSH and systemd read only names that end in <c>.conf</c>.</summary>
    public string Backup => Path + ".before-workstation";

    /// <summary>Gets whether the present file was written by another program.</summary>
    public bool IsForeign => Previous is not null && !Previous.Content.Span.StartsWith(TemplateText.Utf8.GetBytes(SshListenerFiles.Header));

    /// <summary>Gets whether the file has the content, and no other account can change it.</summary>
    public bool IsInstalled =>
        Previous?.Mode is { } mode && Previous.Content.Span.SequenceEqual(Content.Span) && (mode & HomeFileModes.WritableByOthers) == 0;

    /// <summary>Gets the part of the plan about the file. The digest is the one that <c>sha256sum</c> prints for the installed file.</summary>
    public string Description => $"install {Path} (SHA-256 {AuthorizedKeysText.Digest(Content.Span)})"
        + (IsForeign ? $", and keep the present file, which another program wrote, as {Backup}" : string.Empty);
}
