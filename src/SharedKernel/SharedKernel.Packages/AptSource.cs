namespace SharedKernel.Packages;

/// <summary>One vendor apt repository of the <c>sources.apt</c> list, with its signing key tracked in the repository.</summary>
/// <param name="Name">The plain name of the installed key and source list.</param>
/// <param name="KeyFile">The repository-relative path of the signing key, ending in <c>.asc</c> or <c>.gpg</c>.</param>
/// <param name="KeySha256">The SHA-256 of the signing key.</param>
/// <param name="Uri">The HTTPS address of the repository.</param>
/// <param name="Suite">The suite, or <c>{codename}</c> for the release codename of the host.</param>
/// <param name="Components">The components.</param>
/// <param name="Architectures">Optional. The architectures that apt reads from the repository; all configured ones by default.</param>
internal sealed record AptSource(
    string Name, string KeyFile, string KeySha256, string Uri, string Suite, string[] Components, string[]? Architectures = null)
{
    /// <summary>The suite that stands for the release codename of the host.</summary>
    internal const string Codename = "{codename}";

    /// <summary>Gets the installed path of the signing key.</summary>
    internal string KeyPath => $"/etc/apt/keyrings/{Name}{KeyFile[^4..]}";

    /// <summary>Gets the installed path of the source list.</summary>
    internal string ListPath => $"/etc/apt/sources.list.d/{Name}.list";

    /// <summary>Gets whether the source line depends on the release codename of the host.</summary>
    internal bool NeedsCodename => Suite == Codename;

    /// <summary>Returns the content of the source list for a host with the given release codename.</summary>
    internal string SourceLine(string codename)
    {
        var architectures = Architectures is null ? string.Empty : $"arch={string.Join(',', Architectures)} ";
        return $"deb [{architectures}signed-by={KeyPath}] {Address} {ResolveSuite(codename)} {string.Join(' ', Components)}\n";
    }

    /// <summary>Returns the paths under which apt keeps the signed index of the repository: one file, or the older pair.</summary>
    internal string[] IndexPaths(string codename)
    {
        // WHY: apt names a list file after the address, with '_' for '/', and escapes a literal '_' first.
        var address = new Uri(Address);
        var name = $"{address.Host}{address.AbsolutePath.TrimEnd('/')}/dists/{ResolveSuite(codename)}/";
        var prefix = "/var/lib/apt/lists/" + name.Replace("_", "%5f", StringComparison.Ordinal).Replace('/', '_');
        return [prefix + "InRelease", prefix + "Release"];
    }

    private string Address => new Uri(Uri).AbsoluteUri;

    private string ResolveSuite(string codename) => NeedsCodename ? codename : Suite;
}
