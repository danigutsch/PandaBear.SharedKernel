using System.Globalization;

namespace SharedKernel.Inventory.Tool;

/// <summary>Validates the names, origins and durations that OpenCloud declarations and commands carry before any request is built from them.</summary>
internal static class OpenCloudNames
{
    /// <summary>The WebDAV path of the authenticated user's own space; OpenCloud maps it to whoever authenticated.</summary>
    internal const string WebDavPath = "remote.php/webdav/";

    /// <summary>Accepts an account name that is safe to put in a query string and a Basic credential.</summary>
    internal static bool IsUser(string? value)
        => value is { Length: > 0 and <= 64 } && value.All(static c => char.IsAsciiLetterOrDigit(c) || c is '.' or '_' or '-' or '@');

    /// <summary>Accepts a portable environment-variable name.</summary>
    internal static bool IsReference(string? value)
        => value is { Length: > 0 } && (char.IsAsciiLetter(value[0]) || value[0] == '_') && value.All(static c => char.IsAsciiLetterOrDigit(c) || c == '_');

    /// <summary>Accepts a whole number of minutes or hours, such as <c>8760h</c>, which is the form the app-token service reads.</summary>
    internal static bool IsExpiry(string? value)
        => value is { Length: >= 2 and <= 8 } && value[^1] is 'm' or 'h' && int.TryParse(value.AsSpan(0, value.Length - 1), NumberStyles.None, CultureInfo.InvariantCulture, out var amount) && amount > 0;

    /// <summary>Accepts an HTTPS origin, or an HTTP origin only for a loopback address, without credentials, path, query or fragment.</summary>
    internal static Uri? Origin(string? value)
        => Uri.TryCreate(value, UriKind.Absolute, out var uri) && uri.Host.Length > 0 && uri.UserInfo.Length == 0 && uri.Query.Length == 0 && uri.Fragment.Length == 0
            && uri.AbsolutePath == "/" && (uri.Scheme == Uri.UriSchemeHttps || (uri.Scheme == Uri.UriSchemeHttp && uri.IsLoopback)) ? uri : null;

    /// <summary>Gets the personal-space WebDAV collection of an origin.</summary>
    internal static Uri Collection(Uri server) => new(server, WebDavPath);

    /// <summary>Reads a positive, finite per-request deadline within the supported timer range.</summary>
    internal static TimeSpan? Deadline(double seconds)
        => double.IsFinite(seconds) && seconds > 0 && seconds <= (uint.MaxValue - 1L) / 1000d ? TimeSpan.FromSeconds(seconds) : null;
}
