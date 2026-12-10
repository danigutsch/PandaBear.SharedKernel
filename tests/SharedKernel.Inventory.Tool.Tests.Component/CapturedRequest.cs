namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>One request exactly as a fake server received it: the method, the full address, every header and the body.</summary>
/// <param name="Method">The HTTP method.</param>
/// <param name="Uri">The full request address.</param>
/// <param name="Headers">Every request and content header, with its values joined by a comma.</param>
/// <param name="Body">The request body, or an empty string.</param>
internal sealed record CapturedRequest(string Method, Uri Uri, IReadOnlyDictionary<string, string> Headers, string Body)
{
    /// <summary>Gets the path and query of the request address.</summary>
    internal string PathAndQuery => Uri.PathAndQuery;

    /// <summary>Gets a header value, or <see langword="null"/> when the request had none.</summary>
    /// <param name="name">The header name, compared without regard to case.</param>
    internal string? Header(string name) => Headers.TryGetValue(name, out var value) ? value : null;

    /// <summary>Parses the body as a form into its decoded fields.</summary>
    internal Dictionary<string, string> Form()
        => Body.Split('&', StringSplitOptions.RemoveEmptyEntries).Select(static pair => pair.Split('=', 2)).ToDictionary(static pair => Unescape(pair[0]), static pair => Unescape(pair.Length > 1 ? pair[1] : string.Empty), StringComparer.Ordinal);

    /// <summary>Captures a request and its already-read body.</summary>
    /// <param name="request">The request.</param>
    /// <param name="body">The body that was read from the request content.</param>
    internal static CapturedRequest From(HttpRequestMessage request, string body)
    {
        ArgumentNullException.ThrowIfNull(request);
        var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var header in request.Headers.Concat(request.Content?.Headers ?? Enumerable.Empty<KeyValuePair<string, IEnumerable<string>>>()))
        {
            headers[header.Key] = string.Join(",", header.Value);
        }

        return new(request.Method.Method, request.RequestUri!, headers, body);
    }

    private static string Unescape(string value) => Uri.UnescapeDataString(value.Replace('+', ' '));
}
