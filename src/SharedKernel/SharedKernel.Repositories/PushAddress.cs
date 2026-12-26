using System.Buffers;

namespace SharedKernel.Repositories;

/// <summary>Decides whether the address of a remote can be used without a risk that it holds credentials.</summary>
internal static class PushAddress
{
    private const string SchemeEnd = "://";
    private static readonly SearchValues<char> HelperNames =
        SearchValues.Create("ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789+-.");

    /// <summary>
    /// Returns whether Git can receive an address: a local path, <c>host:path</c>, or a URL of a known scheme, without a
    /// password, without any user name for HTTP, and without a query, fragment, control character or remote helper.
    /// </summary>
    public static bool IsWithoutCredentials(string address)
    {
        if (string.IsNullOrWhiteSpace(address) || address.StartsWith('-', StringComparison.Ordinal) || address.Any(char.IsControl) || NamesHelper(address))
        {
            return false;
        }

        var end = address.IndexOf(SchemeEnd, StringComparison.Ordinal);
        return end >= 0
            ? IsUrlWithoutCredentials(address[..end], address[(end + SchemeEnd.Length)..])
            : IsPathWithoutCredentials(address);
    }

    private static bool NamesHelper(string address)
    {
        var end = address.AsSpan().IndexOfAnyExcept(HelperNames);
        return end > 0 && address.AsSpan(end).StartsWith("::", StringComparison.Ordinal);
    }

    private static bool IsUrlWithoutCredentials(string scheme, string rest)
    {
        if (rest.AsSpan().ContainsAny('?', '#', '\\'))
        {
            return false;
        }

        var authority = rest.Split('/', 2)[0];
        var userEnd = authority.LastIndexOf('@', StringComparison.Ordinal);
        return scheme.ToUpperInvariant() switch
        {
            "SSH" => userEnd < 0 || !authority.AsSpan(0, userEnd).ContainsAny(':', '%'),
            "HTTPS" or "HTTP" or "GIT" or "FILE" => userEnd < 0,
            _ => false,
        };
    }

    private static bool IsPathWithoutCredentials(string address)
    {
        var host = address.Split('/', 2)[0];
        var userEnd = host.LastIndexOf('@', StringComparison.Ordinal);
        return !NamesHttp(host) && (userEnd < 0 || !host.AsSpan(0, userEnd).Contains(':'));
    }

    private static bool NamesHttp(string host) =>
        host.StartsWith("https:", StringComparison.OrdinalIgnoreCase) || host.StartsWith("http:", StringComparison.OrdinalIgnoreCase);
}
