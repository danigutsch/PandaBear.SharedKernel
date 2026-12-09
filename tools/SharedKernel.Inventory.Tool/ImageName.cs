using System.Text.RegularExpressions;

namespace SharedKernel.Inventory.Tool;

/// <summary>Splits and validates the names in an image reference: the registry host, the repository path, the tag and the digest.</summary>
internal static partial class ImageName
{
    /// <summary>Splits <c>host/path:tag@sha256:...</c> into its repository, tag and digest. Any of the three may come back empty.</summary>
    internal static (string Repository, string Tag, string Digest) SplitReference(string reference)
    {
        var at = reference.IndexOf('@', StringComparison.Ordinal);
        var name = at < 0 ? reference : reference[..at];
        var digest = at < 0 ? string.Empty : reference[(at + 1)..];
        var colon = name.LastIndexOf(':', StringComparison.Ordinal);

        // A colon before a slash belongs to a registry port, and with no colon at all the whole name is the repository.
        return colon < 0 || name.AsSpan(colon + 1).Contains('/') ? (name, string.Empty, digest) : (name[..colon], name[(colon + 1)..], digest);
    }

    /// <summary>Splits <c>host/owner/image</c> into the registry host and the path. A name without a registry host is Docker Hub, and a single component there is under <c>library/</c>.</summary>
    internal static (string Host, string Path) Split(string repository)
    {
        var slash = repository.IndexOf('/', StringComparison.Ordinal);
        var host = slash < 0 ? repository : repository[..slash];
        var path = slash < 0 ? string.Empty : repository[(slash + 1)..];
        if (!host.Contains('.', StringComparison.Ordinal) && !host.Contains(':', StringComparison.Ordinal) && host != "localhost")
        {
            (host, path) = ("docker.io", repository);
        }

        return host == "docker.io" && !path.Contains('/', StringComparison.Ordinal) ? (host, "library/" + path) : (host, path);
    }

    /// <summary>Returns the one spelling that two references to the same repository share.</summary>
    internal static string Canonical(string repository)
    {
        var (host, path) = Split(repository);
        return $"{host}/{path}";
    }

    /// <summary>Returns the host that answers the registry API; nothing serves it at the name <c>docker.io</c>.</summary>
    internal static string ApiHost(string host) => host == "docker.io" ? "registry-1.docker.io" : host;

    /// <summary>Returns whether the path follows the repository name grammar of the distribution specification.</summary>
    internal static bool IsValidPath(string path) => PathPattern().IsMatch(path);

    /// <summary>Returns whether the tag follows the tag grammar of the distribution specification.</summary>
    internal static bool IsValidTag(string tag) => TagPattern().IsMatch(tag);

    /// <summary>Returns whether the digest is the form a pull resolves: <c>sha256:</c> and 64 lowercase hexadecimal digits.</summary>
    internal static bool IsDigest(string digest) => DigestPattern().IsMatch(digest);

    [GeneratedRegex(@"^[a-z0-9]+(?:(?:[._]|__|-+)[a-z0-9]+)*(?:/[a-z0-9]+(?:(?:[._]|__|-+)[a-z0-9]+)*)*$", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex PathPattern();

    [GeneratedRegex(@"^[A-Za-z0-9_][A-Za-z0-9._-]{0,127}$", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex TagPattern();

    [GeneratedRegex("^sha256:[0-9a-f]{64}$", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex DigestPattern();
}
