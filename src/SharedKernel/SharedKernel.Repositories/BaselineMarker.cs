using System.Security.Cryptography;
using System.Text;

namespace SharedKernel.Repositories;

/// <summary>
/// The first line of a managed file: a comment that holds the SHA-256 of the content after it. Markdown and MSBuild files
/// (<c>.props</c>, <c>.targets</c>) use an XML comment, a <c>testconfig.json</c> a <c>//</c> comment and every other file a <c>#</c> comment. A shebang line and an XML
/// declaration stay first, and the marker follows them.
/// </summary>
internal static class BaselineMarker
{
    /// <summary>The file name of the configuration of a test application.</summary>
    public const string TestConfigurationName = "testconfig.json";

    private const string Prefix = "Managed by sharedkernel-repo baseline (sha256 ";
    private const string Suffix = "); change the baseline configuration instead of editing this file.";
    private const int HashLength = 64;

    /// <summary>Returns <paramref name="body"/> preceded by its marker line.</summary>
    public static string Compose(string path, string body)
    {
        var at = MarkerStart(path, body);
        return body[..at] + Line(path, Hash(body)) + "\n" + body[at..];
    }

    /// <summary>Returns the lowercase hexadecimal SHA-256 of the UTF-8 bytes of <paramref name="body"/>.</summary>
    public static string Hash(string body) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(body)));

    /// <summary>Splits LF-normalized <paramref name="text"/> into the marker hash and the body after it.</summary>
    /// <returns><see langword="false"/> when the first line is not a marker for <paramref name="path"/>.</returns>
    public static bool TryRead(string path, string text, out string hash, out string body)
    {
        hash = body = string.Empty;
        var start = MarkerStart(path, text);
        var lineEnd = start < 0 ? -1 : text.IndexOf('\n', start, StringComparison.Ordinal);
        if (start < 0 || lineEnd < 0)
        {
            return false;
        }

        var template = Line(path, new string('0', HashLength));
        var hashStart = template.IndexOf(new string('0', HashLength), StringComparison.Ordinal);
        var line = text[start..lineEnd];
        if (line.Length != template.Length
            || !line.StartsWith(template[..hashStart], StringComparison.Ordinal)
            || !line.EndsWith(template[(hashStart + HashLength)..], StringComparison.Ordinal))
        {
            return false;
        }

        var candidate = line.Substring(hashStart, HashLength);
        if (!candidate.All(static c => char.IsAsciiDigit(c) || c is >= 'a' and <= 'f'))
        {
            return false;
        }

        hash = candidate;
        body = text[..start] + text[(lineEnd + 1)..];
        return true;
    }

    /// <summary>Tells whether <paramref name="path"/> names an MSBuild file that the baseline can own.</summary>
    public static bool IsMsBuildFile(string path) =>
        path.EndsWith(".props", StringComparison.OrdinalIgnoreCase) || path.EndsWith(".targets", StringComparison.OrdinalIgnoreCase);

    // A script keeps its shebang on the first line, and nothing may precede an XML declaration, so the marker follows them.
    private static int MarkerStart(string path, string text)
    {
        if (IsMsBuildFile(path))
        {
            return AfterXmlDeclaration(text);
        }

        if (!text.StartsWith("#!", StringComparison.Ordinal))
        {
            return 0;
        }

        var end = text.IndexOf('\n', StringComparison.Ordinal);
        return end < 0 ? -1 : end + 1;
    }

    // The declaration can share its line with the root element, so the marker follows the declaration, not the line.
    private static int AfterXmlDeclaration(string text)
    {
        const string DeclarationEnd = "?>";
        if (!text.StartsWith("<?xml", StringComparison.Ordinal))
        {
            return 0;
        }

        var end = text.IndexOf(DeclarationEnd, StringComparison.Ordinal);
        if (end < 0)
        {
            return 0;
        }

        var after = end + DeclarationEnd.Length;
        return text.AsSpan(after).StartsWith("\n", StringComparison.Ordinal) ? after + 1 : after;
    }

    /// <summary>
    /// Tells whether <paramref name="path"/> names a JSON file whose reader is known to accept comments: the configuration
    /// file of a test application, <c>testconfig.json</c> or <c>&lt;name&gt;.testconfig.json</c>, which Microsoft.Testing.Platform reads.
    /// </summary>
    public static bool IsCommentedJsonFile(string path) =>
        path.Equals(TestConfigurationName, StringComparison.Ordinal)
        || path.EndsWith("/" + TestConfigurationName, StringComparison.Ordinal)
        || path.EndsWith("." + TestConfigurationName, StringComparison.Ordinal);

    private static string Line(string path, string hash)
    {
        if (path.EndsWith(".md", StringComparison.OrdinalIgnoreCase) || IsMsBuildFile(path))
        {
            return $"<!-- {Prefix}{hash}{Suffix} -->";
        }

        return IsCommentedJsonFile(path) ? $"// {Prefix}{hash}{Suffix}" : $"# {Prefix}{hash}{Suffix}";
    }
}
