using System.Text.RegularExpressions;

namespace SharedKernel.Inventory.Tool;

/// <summary>
/// What counts as a pin. A tag is a name, not an identity, so a reference names both: an exact version tag and the sha256 digest that a pull resolves. The tag
/// stays because a bare digest does not say which version it pins, and a floating tag beside a digest is not harmless, because it is what the next bump reads.
/// </summary>
internal static partial class ImagePinRule
{
    private static readonly HashSet<string> Floating = new(["latest", "main", "master", "stable", "edge", "develop"], StringComparer.OrdinalIgnoreCase);

    /// <summary>Returns whether the tag is one that moves: <c>latest</c>, <c>main</c>, <c>master</c>, <c>stable</c>, <c>edge</c> or <c>develop</c>.</summary>
    internal static bool IsFloating(string tag) => Floating.Contains(tag);

    /// <summary>Returns why the tag is not an exact version, or <see langword="null"/> when it is.</summary>
    /// <param name="reference">The reference.</param>
    /// <param name="exceptions">The repositories that publish no tag with an exact leading version; their tag needs a dotted version anywhere.</param>
    internal static string? TagProblem(ImageReference reference, IReadOnlyList<ImageAllowance> exceptions)
    {
        var tag = reference.Tag;
        if (tag.Length == 0)
        {
            return reference.Digest.Length > 0
                ? "has a digest and no tag, so nothing says which version it pins"
                : "has no tag";
        }

        if (tag.Contains('$', StringComparison.Ordinal) || tag.Contains('{', StringComparison.Ordinal))
        {
            return $"tag '{tag}' is built from a variable, so no pin can be proven";
        }

        if (IsFloating(tag))
        {
            return $"tag '{tag}' floats";
        }

        var excepted = exceptions.Any(allowance => ImageName.Canonical(allowance.Name) == ImageName.Canonical(reference.Repository));
        return (excepted ? DottedVersion() : ExactVersion()).IsMatch(tag)
            ? null
            : $"tag '{tag}' is not an exact version; the leading version component needs a dot, as in 1.2.3 or v1.2.3-alpine";
    }

    /// <summary>Returns why the digest is not one a pull resolves, or <see langword="null"/> when it is.</summary>
    internal static string? DigestProblem(string digest)
        => digest.Length == 0 ? "has no digest" : ImageName.IsDigest(digest) ? null : "digest is not sha256: followed by 64 lowercase hexadecimal digits";

    [GeneratedRegex(@"^v?\d+\.\d+", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex ExactVersion();

    [GeneratedRegex(@"\d+\.\d+", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex DottedVersion();
}
