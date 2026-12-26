namespace SharedKernel.CI.Forgejo;

/// <summary>
/// Names one file to upload as a
/// <see href="https://forgejo.org/docs/latest/user/packages/generic/">generic package</see> of a Forgejo instance. The file
/// keeps its name in the package.
/// </summary>
/// <param name="Server">The HTTPS address of the instance, such as <c>https://codeberg.org</c>.</param>
/// <param name="Owner">The user or organization that owns the package; a name that <see cref="IsName"/> accepts.</param>
/// <param name="Package">The package; a name that <see cref="IsName"/> accepts.</param>
/// <param name="Version">The version of the package; a name that <see cref="IsName"/> accepts, which is narrower than what the registry takes.</param>
/// <param name="File">The path of the file. Its name must be one that <see cref="IsName"/> accepts.</param>
/// <param name="Sha256">The SHA-256 that the file must have, as 64 lowercase hexadecimal digits.</param>
public sealed record ForgejoPackageFile(Uri Server, string Owner, string Package, string Version, string File, string Sha256)
{
    /// <summary>
    /// Reports whether <paramref name="value"/> can be one segment of a package address: only ASCII letters, digits,
    /// <c>.</c>, <c>-</c>, <c>+</c> and <c>_</c>, the characters that the registry accepts in a package and a file name,
    /// and not dots alone, which would name another address.
    /// </summary>
    /// <param name="value">An owner, a package, a version or a file name.</param>
    /// <returns><see langword="true"/> for such a name.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="value"/> is <see langword="null"/>.</exception>
    public static bool IsName(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        return value.Any(static character => character != '.')
            && value.All(static character => char.IsAsciiLetterOrDigit(character) || character is '.' or '-' or '+' or '_');
    }
}
