using SharedKernel.ConfigurationFiles.Yaml;
using static SharedKernel.Inventory.Tool.SiteDeclarationFields;

namespace SharedKernel.Inventory.Tool;

/// <summary>Reads the parts that the sign-in smoke declarations share: origins, identifiers and the break-glass account.</summary>
internal static class SmokeDeclaration
{
    /// <summary>Reads an origin: HTTPS, or HTTP only for a loopback address, without credentials, path, query or fragment.</summary>
    /// <exception cref="FormatException">The value is not such an origin.</exception>
    internal static Uri Origin(YamlValue value)
        => Uri.TryCreate(Text(value), UriKind.Absolute, out var uri) && uri.Host.Length > 0 && uri.UserInfo.Length == 0 && uri.Query.Length == 0 && uri.Fragment.Length == 0
            && uri.AbsolutePath == "/" && (uri.Scheme == Uri.UriSchemeHttps || (uri.Scheme == Uri.UriSchemeHttp && uri.IsLoopback))
                ? uri
                : throw new FormatException("An origin must be https, or http only for a loopback address, without credentials, path, query or fragment.");

    /// <summary>Reads an identifier such as a slug or a client id.</summary>
    /// <exception cref="FormatException">The value is longer than 128 characters or holds anything but letters, digits, <c>-</c>, <c>_</c> and <c>.</c>.</exception>
    internal static string Identifier(YamlValue value, string what)
        => Text(value) is { Length: <= 128 } text && text.All(static c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_' or '.') ? text : throw new FormatException($"{what} is invalid.");

    /// <summary>Reads the name of an environment variable.</summary>
    /// <exception cref="FormatException">The value holds a <c>=</c>, white space or more than 128 characters, so it may hold a credential.</exception>
    internal static string Reference(YamlValue value)
        => Text(value) is { Length: <= 128 } text && !text.Contains('=', StringComparison.Ordinal) && !text.Any(char.IsWhiteSpace)
            ? text : throw new FormatException("A reference must name an environment variable, not hold a credential.");

    /// <summary>Reads the <c>breakGlass</c> section.</summary>
    /// <exception cref="FormatException">The section is incomplete or holds an invalid user or reference.</exception>
    internal static SmokeBreakGlass BreakGlass(YamlValue node)
    {
        var fields = Fields(node, "user", "passwordRef");
        return new(Text(fields["user"]) is { Length: <= 64 } user && user.All(static c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_' or '.' or '@' or '+')
            ? user : throw new FormatException("breakGlass.user is invalid."), Reference(fields["passwordRef"]));
    }
}
