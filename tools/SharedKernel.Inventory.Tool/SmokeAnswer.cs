namespace SharedKernel.Inventory.Tool;

/// <summary>What a service answered to one request, with the status zero for no answer.</summary>
/// <param name="Status">The HTTP status, or zero when the service did not answer within the deadline or the connection failed.</param>
/// <param name="Location">The <c>Location</c> header, or <see langword="null"/> when there was none. A redirect is reported, never followed.</param>
/// <param name="Body">The bounded body as text, or an empty string when there was none or it was larger than the limit.</param>
/// <param name="Cookies">The <c>name=value</c> pair of each cookie that the service set, without its attributes.</param>
/// <param name="Headers">The response headers other than <c>Set-Cookie</c>, by name; a header that repeats keeps its values joined by a comma. Never printed, only read by the checks that name a header.</param>
/// <param name="Raw">The bounded body as bytes, for the checks that hash a binary answer, or <see langword="null"/> when there was none or it was larger than the limit.</param>
internal sealed record SmokeAnswer(int Status, Uri? Location, string Body, IReadOnlyList<string> Cookies, IReadOnlyDictionary<string, string>? Headers = null, byte[]? Raw = null)
{
    /// <summary>Gets the answer of a service that did not answer.</summary>
    internal static SmokeAnswer Silent => new(0, null, string.Empty, []);

    /// <summary>Reads one response header, case-insensitively.</summary>
    /// <param name="name">The header name.</param>
    /// <returns>The value, or <see langword="null"/> when the service sent no such header.</returns>
    internal string? Header(string name) => Headers?.FirstOrDefault(pair => string.Equals(pair.Key, name, StringComparison.OrdinalIgnoreCase)).Value;

    /// <summary>Gets a value indicating whether the status is one of the redirect statuses.</summary>
    internal bool IsRedirect => Status is 301 or 302 or 303 or 307 or 308;
}
