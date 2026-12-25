namespace SharedKernel.Packages;

/// <summary>One system remote of the <c>sources.flatpak</c> list.</summary>
/// <param name="Name">The remote name.</param>
/// <param name="Url">The HTTPS address of the <c>.flatpakrepo</c> file that describes the remote.</param>
/// <param name="RepositoryUrl">Optional. The repository address that the added remote has; the directory of <paramref name="Url"/> by default.</param>
/// <param name="Sha256">Optional. The SHA-256 of the file at <paramref name="Url"/>; without it only HTTPS protects the file.</param>
internal sealed record FlatpakRemote(string Name, string Url, string? RepositoryUrl = null, string? Sha256 = null)
{
    /// <summary>Reports whether a configured remote with the address <paramref name="url"/> is this one.</summary>
    internal bool HasRepository(string url)
    {
        var listed = Uri.TryCreate(url, UriKind.Absolute, out var address) ? address.AbsoluteUri : url;
        var expected = RepositoryUrl ?? Url[..Url.LastIndexOf('/', StringComparison.Ordinal)];
        return string.Equals(listed.TrimEnd('/'), expected.TrimEnd('/'), StringComparison.Ordinal);
    }
}
