using System.Globalization;
using System.Text;
using SharedKernel.IO;

namespace SharedKernel.Repositories;

/// <summary>
/// Verifies the local links, Markdown anchors, and issue references of documentation files in the working tree.
/// </summary>
public static class LinkVerifier
{
    private const int MaxFileBytes = 64 * 1024 * 1024;
    private static readonly UTF8Encoding StrictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);
    private static readonly StringComparison PathComparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;

    /// <summary>
    /// Verifies the documentation files that the <c>links</c> section of the consumer configuration selects, or the
    /// files that <paramref name="paths"/> name when any are given.
    /// </summary>
    /// <param name="rootPath">The repository root.</param>
    /// <param name="paths">Markdown or text files, or directories of Markdown files, relative to the root; empty to use the configured include patterns.</param>
    /// <param name="cancellationToken">The token that cancels the scan.</param>
    /// <returns>How many files were scanned and the findings in path order.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="paths"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">The consumer configuration is invalid or has no links section.</exception>
    public static async Task<LinkVerification> Verify(string rootPath, IReadOnlyList<string> paths, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(paths);

        var configuration = await ConsumerConfigurationFile.Read(rootPath, cancellationToken).ConfigureAwait(false);
        var links = configuration.Links
            ?? throw new InvalidOperationException($"{ConsumerConfigurationFile.RelativePath} has no links section.");
        var (fileCount, issues) = await Verify(rootPath, links, paths, cancellationToken).ConfigureAwait(false);
        return new LinkVerification(fileCount, issues);
    }

    /// <summary>
    /// Scans the files that <paramref name="paths"/> name, or the files that match an include pattern when none is
    /// given, and returns how many it scanned with the findings in path order. A path names a Markdown or text file,
    /// or a directory whose Markdown files are scanned recursively. A path or include pattern that names no
    /// documentation file inside the root is a finding, which precedes those of the files. Files resolve through
    /// symbolic links, and a resolved file outside the root or matching an exclude pattern is skipped.
    /// </summary>
    internal static async Task<(int FileCount, IReadOnlyList<VerificationIssue> Issues)> Verify(
        string rootPath,
        LinkConfiguration configuration,
        IReadOnlyList<string> paths,
        CancellationToken cancellationToken)
    {
        var root = RealPath.Resolve(Path.GetFullPath(rootPath));
        var (files, issues) = DocumentationFiles.Select(root, configuration, paths);
        foreach (var (relative, path) in files)
        {
            var (text, failure) = await ReadText(path, cancellationToken).ConfigureAwait(false);
            if (text is null)
            {
                issues.Add(new VerificationIssue(relative, failure!));
                continue;
            }

            foreach (var (line, message) in await Validate(root, path, relative, text, cancellationToken).ConfigureAwait(false))
            {
                issues.Add(new VerificationIssue(string.Create(CultureInfo.InvariantCulture, $"{relative}:{line}"), message));
            }
        }

        return (files.Count, issues);
    }

    private static async Task<List<(int Line, string Message)>> Validate(string root, string path, string relative, string text, CancellationToken cancellationToken)
    {
        var lines = MarkdownLinkRules.SplitLines(text);
        var anchors = MarkdownLinkRules.Anchors(text);
        List<(int Line, string Message)> findings = [];
        foreach (var (number, line) in MarkdownLinkRules.NonFencedLines(lines))
        {
            findings.AddRange(MarkdownLinkRules.PolicyFindings(line).Select(message => (number, message)));
        }

        foreach (var (number, line) in MarkdownLinkRules.NonFencedLines(lines))
        {
            foreach (var target in MarkdownLinkRules.LinkTargets(line))
            {
                if (MarkdownLinkRules.IsGitHubIssueOrPullRequestUrl(MarkdownLinkRules.NormalizeTarget(target)))
                {
                    findings.Add((number, MarkdownLinkRules.GitHubIssueOrPullRequestUrl));
                }

                if (await ValidateTarget(root, path, relative, anchors, target, cancellationToken).ConfigureAwait(false) is { } message)
                {
                    findings.Add((number, message));
                }
            }
        }

        return findings;
    }

    private static async Task<string?> ValidateTarget(string root, string path, string relative, HashSet<string> anchors, string target, CancellationToken cancellationToken)
    {
        if (target.Length == 0)
        {
            return "empty link target.";
        }

        var normalized = MarkdownLinkRules.NormalizeTarget(target);
        if (normalized.Length == 0 || MarkdownLinkRules.IsExternalOrSpecial(normalized))
        {
            return null;
        }

        var separator = normalized.IndexOf('#', StringComparison.Ordinal);
        var targetPath = separator < 0 ? normalized : normalized[..separator];
        var fragment = separator < 0 ? string.Empty : normalized[(separator + 1)..];
        var resolved = targetPath.Length == 0
            ? path
            : RealPath.Resolve(Path.Combine(Path.GetDirectoryName(path)!, MarkdownLinkRules.Unquote(targetPath)));
        if (DocumentationFiles.Relative(root, resolved) is null)
        {
            return "link escapes repository: " + target;
        }

        if (!File.Exists(resolved) && !Directory.Exists(resolved))
        {
            return "missing local link target: " + target;
        }

        if (fragment.Length == 0 || MarkdownLinkRules.Lower(MarkdownLinkRules.Suffix(resolved)) != ".md")
        {
            return null;
        }

        // WHY: An unreadable target has no anchors, so its fragment is reported as missing.
        var targetAnchors = anchors;
        if (!string.Equals(resolved, path, PathComparison))
        {
            var linked = await ReadText(resolved, cancellationToken).ConfigureAwait(false);
            targetAnchors = MarkdownLinkRules.Anchors(linked.Text ?? string.Empty);
        }

        return targetAnchors.Contains(MarkdownLinkRules.Lower(MarkdownLinkRules.Unquote(fragment)))
            ? null
            : $"missing Markdown anchor '{fragment}' in {(targetPath.Length == 0 ? relative : targetPath)}";
    }

    private static async Task<(string? Text, string? Failure)> ReadText(string path, CancellationToken cancellationToken)
    {
        byte[]? content;
        try
        {
            content = await BoundedReader.ReadFile(path, MaxFileBytes, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return (null, "cannot be read.");
        }

        if (content is null)
        {
            return (null, "exceeds the 64 MiB size limit.");
        }

        try
        {
            // WHY: Like Python's read_text, a byte order mark stays in the text.
            return (StrictUtf8.GetString(content), null);
        }
        catch (DecoderFallbackException)
        {
            return (null, "is not valid UTF-8.");
        }
    }
}
