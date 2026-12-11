using System.Xml;
using System.Xml.Linq;

namespace SharedKernel.Repositories;

/// <summary>
/// Verifies that the tracked MSBuild files take package versions from central package management and explain each
/// warning they suppress. A deliberate package version is an exception that a comment justifies.
/// </summary>
public static class MsBuildOverrideVerifier
{
    /// <summary>
    /// The prefix of the comment that justifies a package version outside <c>Directory.Packages.props</c>.
    /// </summary>
    public const string VersionExceptionMarker = "version-override:";

    /// <summary>
    /// The fewest characters that a justification or a <c>NoWarn</c> explanation holds, after surrounding white space
    /// and the marker are removed.
    /// </summary>
    public const int MinimumReasonLength = 20;

    private const string CentralVersionsFile = "Directory.Packages.props";

    private const string VersionRemedy =
        $"Declare the version in {CentralVersionsFile}, or justify the exception in a '<!-- {VersionExceptionMarker} <reason> -->' comment directly above it.";

    private static readonly string NoWarnRemedy =
        $"Explain the suppression in an XML comment of at least {MinimumReasonLength} characters.";

    /// <summary>
    /// Reports, for each tracked <c>*.props</c>, <c>*.targets</c>, and <c>*proj</c> file in ordinal path order and
    /// then in document order: a file that cannot be read or is not XML; a <c>VersionOverride</c> attribute or child
    /// element of a <c>PackageReference</c>; a <c>Version</c> attribute or child element of a <c>PackageReference</c>
    /// in a file whose directory or a parent directory under the root has a tracked <c>Directory.Packages.props</c>;
    /// and a <c>NoWarn</c> element or attribute. A version is accepted when the nearest node before its element is a
    /// comment that ends on the line above it, starts with <see cref="VersionExceptionMarker"/>, and gives a reason of
    /// at least <see cref="MinimumReasonLength"/> characters. A <c>NoWarn</c> is accepted after such a comment of at
    /// least <see cref="MinimumReasonLength"/> characters, with or without the marker.
    /// </summary>
    /// <param name="rootPath">The repository root.</param>
    /// <param name="cancellationToken">Cancels the check.</param>
    /// <returns>The findings, or none when every file follows the rules.</returns>
    /// <exception cref="ArgumentException"><paramref name="rootPath"/> is <see langword="null"/> or empty.</exception>
    /// <exception cref="InvalidOperationException">Git cannot list the index.</exception>
    /// <exception cref="TimeoutException">Git does not list the index in time.</exception>
    public static async Task<IReadOnlyList<VerificationIssue>> Verify(string rootPath, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(rootPath);
        var root = Path.GetFullPath(rootPath);
        var tracked = await GitTrackedFiles.Read(root, ["."], cancellationToken).ConfigureAwait(false);
        var paths = tracked.Where(IsMsBuildFile).Order(StringComparer.Ordinal).ToArray();
        var files = await MsBuildFileSet.Read(root, paths, cancellationToken).ConfigureAwait(false);
        List<VerificationIssue> issues = [];
        foreach (var path in paths)
        {
            if (files.Find(path, out var failure) is not { } project)
            {
                issues.Add(new VerificationIssue(path, failure ?? "Cannot be read."));
                continue;
            }

            var separator = path.LastIndexOf('/', StringComparison.Ordinal);
            var central = files.FindAbove(separator < 0 ? string.Empty : path[..separator], CentralVersionsFile) is not null;
            foreach (var element in project.DescendantsAndSelf())
            {
                Check(path, element, central, issues);
            }
        }

        return issues;
    }

    private static void Check(string path, XElement element, bool central, List<VerificationIssue> issues)
    {
        var name = element.Name.LocalName;
        if (name == "PackageReference")
        {
            CheckVersion(path, element, element.Attribute("VersionOverride") is not null, "VersionOverride", issues);
            CheckVersion(path, element, central && element.Attribute("Version") is not null, "Version", issues);
        }
        else if (element.Parent?.Name.LocalName == "PackageReference" && name is "VersionOverride" or "Version")
        {
            CheckVersion(path, element, name == "VersionOverride" || central, name, issues);
        }

        if (name == "NoWarn" && !IsExplained(element, marker: null))
        {
            issues.Add(Issue(path, element, $"NoWarn has no comment directly above it. {NoWarnRemedy}"));
        }

        if (element.Attribute("NoWarn") is not null && !IsExplained(element, marker: null))
        {
            issues.Add(Issue(path, element, $"{name} {Identity(element)}sets NoWarn without a comment directly above it. {NoWarnRemedy}"));
        }
    }

    private static void CheckVersion(string path, XElement element, bool reported, string setting, List<VerificationIssue> issues)
    {
        if (reported && !IsExplained(element, VersionExceptionMarker))
        {
            var reference = element.Name.LocalName == "PackageReference" ? element : element.Parent!;
            issues.Add(Issue(path, element, $"PackageReference {Identity(reference)}sets {setting}. {VersionRemedy}"));
        }
    }

    // True when the nearest node before the element is a comment that ends on the line above it and holds a long enough reason after the marker.
    private static bool IsExplained(XElement element, string? marker)
    {
        var previous = element.PreviousNode;
        while (previous is XText text && string.IsNullOrWhiteSpace(text.Value))
        {
            previous = previous.PreviousNode;
        }

        if (previous is not XComment comment || !IsDirectlyAbove(comment, element))
        {
            return false;
        }

        var reason = comment.Value.Trim();
        if (marker is not null)
        {
            if (!reason.StartsWith(marker, StringComparison.Ordinal))
            {
                return false;
            }

            reason = reason[marker.Length..].Trim();
        }

        return reason.Length >= MinimumReasonLength;
    }

    private static bool IsDirectlyAbove(XComment comment, XElement element)
    {
        var start = ((IXmlLineInfo)comment).LineNumber;
        var end = start + comment.Value.Count(static character => character == '\n');
        return ((IXmlLineInfo)element).LineNumber - end <= 1;
    }

    private static string Identity(XElement element) =>
        (element.Attribute("Include") ?? element.Attribute("Update"))?.Value is { } identity ? $"'{identity}' " : string.Empty;

    private static VerificationIssue Issue(string path, XElement element, string message) =>
        new(path, $"Line {((IXmlLineInfo)element).LineNumber}: {message}");

    private static bool IsMsBuildFile(string path) =>
        path.EndsWith(".props", StringComparison.Ordinal)
        || path.EndsWith(".targets", StringComparison.Ordinal)
        || Path.GetExtension(path).EndsWith("proj", StringComparison.Ordinal);
}
