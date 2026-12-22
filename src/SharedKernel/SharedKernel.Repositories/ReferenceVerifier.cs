using System.Globalization;
using System.IO.Enumeration;
using System.Text;
using SharedKernel.IO;

namespace SharedKernel.Repositories;

/// <summary>
/// Verifies that the tracked text files of a repository reference no issue or pull request.
/// </summary>
public static class ReferenceVerifier
{
    private const int MaxFileBytes = 64 * 1024 * 1024;
    private static readonly UTF8Encoding StrictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);
    private static readonly string[] StyleSheetExtensions = [".css", ".less", ".sass", ".scss"];

    /// <summary>
    /// Scans the working-tree content of the tracked text files that the <c>references</c> section of the consumer
    /// configuration includes and does not exclude.
    /// </summary>
    /// <param name="rootPath">The repository root.</param>
    /// <param name="cancellationToken">The token that cancels the scan.</param>
    /// <returns>How many files were scanned, and the findings in path and line order followed by the exclusions that match no scanned file.</returns>
    /// <exception cref="InvalidOperationException">
    /// The consumer configuration is invalid or has no references section, or Git cannot list the index.
    /// </exception>
    /// <exception cref="TimeoutException">Git does not list the index in time.</exception>
    public static async Task<ReferenceVerification> Verify(string rootPath, CancellationToken cancellationToken)
    {
        var configuration = await ConsumerConfigurationFile.Read(rootPath, cancellationToken).ConfigureAwait(false);
        var references = configuration.References
            ?? throw new InvalidOperationException($"{ConsumerConfigurationFile.RelativePath} has no references section.");
        return await Verify(rootPath, references, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Scans each tracked text file that an include pattern matches and no exclusion matches. A file is text unless
    /// Git sees binary content in the index or the working tree, or its <c>text</c> attribute is unset, as the
    /// <c>binary</c> macro unsets it. Symbolic links, submodules, and files missing from the working tree are skipped.
    /// </summary>
    /// <exception cref="InvalidOperationException">Git cannot list the index.</exception>
    /// <exception cref="TimeoutException">Git does not list the index in time.</exception>
    internal static async Task<ReferenceVerification> Verify(string rootPath, ReferenceConfiguration configuration, CancellationToken cancellationToken)
    {
        var root = Path.GetFullPath(rootPath);
        var matched = new bool[configuration.Exclude.Count];
        var textFiles = await TextFiles(root, cancellationToken).ConfigureAwait(false);
        var files = textFiles
            .Where(file => Matches(configuration.Include, file) && !Excluded(configuration.Exclude, file, matched))
            .Order(StringComparer.Ordinal)
            .ToArray();
        List<VerificationIssue> issues = [];
        foreach (var file in files)
        {
            issues.AddRange(await Check(root, file, cancellationToken).ConfigureAwait(false));
        }

        for (var index = 0; index < matched.Length; index++)
        {
            if (!matched[index])
            {
                issues.Add(new VerificationIssue(
                    ConsumerConfigurationFile.RelativePath,
                    string.Create(CultureInfo.InvariantCulture, $"$.references.exclude[{index}] ({configuration.Exclude[index].Path}) matches no tracked text file.")));
            }
        }

        return new ReferenceVerification(files.Length, issues);
    }

    private static async Task<List<string>> TextFiles(string root, CancellationToken cancellationToken)
    {
        List<string> files = [];
        HashSet<string> seen = new(StringComparer.Ordinal);
        foreach (var record in await GitTrackedFiles.ReadLineEndings(root, cancellationToken).ConfigureAwait(false))
        {
            // WHY: "i/<eol> w/<eol> attr/<attributes>\t<path>"; an unmerged path has a record for each stage.
            var separator = record.IndexOf('\t', StringComparison.Ordinal);
            var fields = separator < 0 ? [] : record[..separator].Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (fields.Length < 3 || !fields[0].StartsWith("i/", StringComparison.Ordinal) || !fields[1].StartsWith("w/", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("Git index inspection failed.");
            }

            if (IsText(fields) && seen.Add(record[(separator + 1)..]))
            {
                files.Add(record[(separator + 1)..]);
            }
        }

        return files;
    }

    // An empty index or working-tree value marks a symbolic link, a submodule, or a file missing from the working tree.
    private static bool IsText(string[] fields) =>
        fields[0] is not ("i/" or "i/-text") && fields[1] is not ("w/" or "w/-text") && fields[2] != "attr/-text";

    private static bool Excluded(IReadOnlyList<ReferenceExclusion> exclusions, string file, bool[] matched)
    {
        var excluded = false;
        for (var index = 0; index < exclusions.Count; index++)
        {
            if (FileSystemName.MatchesSimpleExpression(exclusions[index].Path, file, ignoreCase: false))
            {
                matched[index] = true;
                excluded = true;
            }
        }

        return excluded;
    }

    private static bool Matches(string[] patterns, string file) =>
        patterns.Any(pattern => FileSystemName.MatchesSimpleExpression(pattern, file, ignoreCase: false));

    private static async Task<IEnumerable<VerificationIssue>> Check(string root, string file, CancellationToken cancellationToken)
    {
        var (text, failure) = await Read(Path.Combine(root, file), cancellationToken).ConfigureAwait(false);
        if (text is null)
        {
            return [new VerificationIssue(file, failure!)];
        }

        var syntax = StyleSheetExtensions.Contains(Path.GetExtension(file), StringComparer.OrdinalIgnoreCase) ? ReferenceSyntax.Css : ReferenceSyntax.Text;
        return MarkdownLinkRules.SplitLines(text)
            .SelectMany((line, index) => IssueReferenceRules.Findings(line, syntax)
                .Select(message => new VerificationIssue(string.Create(CultureInfo.InvariantCulture, $"{file}:{index + 1}"), message)))
            .ToArray();
    }

    private static async Task<(string? Text, string? Failure)> Read(string path, CancellationToken cancellationToken)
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
            return (StrictUtf8.GetString(content), null);
        }
        catch (DecoderFallbackException)
        {
            return (null, "is not valid UTF-8.");
        }
    }
}
