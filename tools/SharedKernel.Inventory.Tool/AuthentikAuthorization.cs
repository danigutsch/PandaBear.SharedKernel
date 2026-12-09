using System.Net;

namespace SharedKernel.Inventory.Tool;

/// <summary>Classifies the native response to a real authorization-code request before login.</summary>
internal static class AuthentikAuthorization
{
    /// <summary>Requires a local login flow or a code returned to the exact registered client with the original state.</summary>
    internal static bool Accepted(Uri origin, Uri callback, HttpStatusCode status, Uri? location, string state)
    {
        if (status is not (HttpStatusCode.Redirect or HttpStatusCode.SeeOther or HttpStatusCode.TemporaryRedirect) || location is null
            || !Uri.TryCreate(origin, location, out var target) || target.UserInfo.Length != 0)
        {
            return false;
        }

        var query = Parameters(target.Query);
        if (query.ContainsKey("error") || Parameters(target.Fragment).ContainsKey("error"))
        {
            return false;
        }

        if (target.GetLeftPart(UriPartial.Authority) == origin.GetLeftPart(UriPartial.Authority) && target.AbsolutePath.StartsWith("/if/flow/", StringComparison.Ordinal))
        {
            return true;
        }

        return target.GetLeftPart(UriPartial.Path) == callback.AbsoluteUri && target.Fragment.Length == 0
            && query.TryGetValue("code", out var code) && code.Length > 0 && query.GetValueOrDefault("state") == state;
    }

    /// <summary>Reads the <c>name=value</c> pairs of a query or fragment; a name that occurs twice is read as empty so that it can never match.</summary>
    internal static Dictionary<string, string> Parameters(string part)
    {
        Dictionary<string, string> values = new(StringComparer.Ordinal);
        foreach (var pair in part.TrimStart('?', '#').Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var fields = pair.Split('=', 2);
            var key = Uri.UnescapeDataString(fields[0]);
            if (!values.TryAdd(key, fields.Length == 2 ? Uri.UnescapeDataString(fields[1]) : string.Empty))
            {
                values[key] = string.Empty;
            }
        }

        return values;
    }
}
