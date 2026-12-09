using System.Text.RegularExpressions;
using SharedKernel.ConfigurationFiles.Yaml;
using SharedKernel.IO;

namespace SharedKernel.Inventory.Tool;

/// <summary>Reads the scalar values of generator declarations and catalogs: one-line text, notes, DNS names, labels, repository paths and flags.</summary>
internal static partial class GeneratorValues
{
    private const int MaxLine = 512;
    private const int MaxNote = 4096;

    /// <summary>Reads one line of text without control characters, edge white space or a byte order mark.</summary>
    /// <exception cref="FormatException">The value is not such a line.</exception>
    internal static string Line(YamlValue value, string what)
        => value.Kind == YamlValueKind.Scalar && value.Tag is null && value.Anchor is null && value.Text is { Length: > 0 and <= MaxLine } text && text == text.Trim() && Printable(text, allowNewline: false)
            ? text : throw new FormatException($"{what} must be one line of printable text.");

    /// <summary>Reads text that may span lines, such as a note or a header.</summary>
    /// <exception cref="FormatException">The value is empty, too long or holds a control character other than a line feed.</exception>
    internal static string Block(YamlValue value, string what)
        => value.Kind == YamlValueKind.Scalar && value.Tag is null && value.Anchor is null && value.Text is { Length: <= MaxNote } text && text.Trim().Length > 0 && Printable(text, allowNewline: true)
            ? text : throw new FormatException($"{what} must be printable text.");

    /// <summary>Reads a DNS label.</summary>
    /// <exception cref="FormatException">The value is not a lower-case DNS label.</exception>
    internal static string Label(YamlValue value, string what) => Line(value, what) is var text && DnsLabel().IsMatch(text) ? text : throw new FormatException($"{what} must be a DNS label.");

    /// <summary>Reads a DNS name of at least two labels.</summary>
    /// <exception cref="FormatException">The value is not a lower-case DNS name.</exception>
    internal static string Domain(string text) => text.Length <= 253 && DnsName().IsMatch(text) ? text : throw new FormatException("A domain must be a lower-case DNS name.");

    /// <summary>Reads a repository-relative path.</summary>
    /// <exception cref="FormatException">The value is not a valid repository path.</exception>
    internal static string Path(YamlValue value, string what) => Line(value, what) is var text && RepositoryPath.IsValid(text) ? text : throw new FormatException($"{what} must be a repository-relative path.");

    /// <summary>Reads <c>true</c> or <c>false</c>.</summary>
    /// <exception cref="FormatException">The value is neither.</exception>
    internal static bool Flag(YamlValue value, string what)
        => value is { Kind: YamlValueKind.Scalar, IsPlain: true, Tag: null } && value.Text is "true" or "false" ? value.Text == "true" : throw new FormatException($"{what} must be true or false.");

    /// <summary>Reads an identifier such as a service id or a user name used in a file name.</summary>
    /// <exception cref="FormatException">The value is not a plain identifier.</exception>
    internal static string Identifier(YamlValue value, string what)
        => Line(value, what) is var text && text.All(static c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_' or '.') ? text : throw new FormatException($"{what} must hold only letters, digits, '-', '_' and '.'.");

    private static bool Printable(string text, bool allowNewline)
        => text.All(c => (!char.IsControl(c) || (allowNewline && c == '\n')) && c != (char)0xFEFF);

    [GeneratedRegex("^[a-z0-9]([a-z0-9-]{0,61}[a-z0-9])?$", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex DnsLabel();

    [GeneratedRegex("^[a-z0-9]([a-z0-9-]{0,61}[a-z0-9])?(\\.[a-z0-9]([a-z0-9-]{0,61}[a-z0-9])?)+$", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex DnsName();
}
