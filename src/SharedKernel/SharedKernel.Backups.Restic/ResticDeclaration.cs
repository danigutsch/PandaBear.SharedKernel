namespace SharedKernel.Backups.Restic;

/// <summary>The <c>restic</c> section: the installed program and the digest that it must have.</summary>
/// <param name="Path">The program, as an absolute path or below <c>~/</c>.</param>
/// <param name="Sha256">The SHA-256 of the program in hexadecimal digits.</param>
/// <param name="CertificateAuthority">A PEM file with the certificate authorities of the server, or <see langword="null"/> for those of the system.</param>
public sealed record ResticDeclaration(string Path, string Sha256, string? CertificateAuthority = null)
{
    /// <summary>Gets the first problem of the section, or <see langword="null"/>.</summary>
    internal string? Problem => this switch
    {
        _ when !BackupRules.IsHomePath(Path) => "path must be an absolute path or start with ~/.",
        _ when !BackupRules.IsSha256(Sha256) => "sha256 must be 64 hexadecimal digits.",
        _ when CertificateAuthority is not null && !BackupRules.IsHomePath(CertificateAuthority) =>
            "certificateAuthority must be an absolute path or start with ~/.",
        _ => null,
    };
}
