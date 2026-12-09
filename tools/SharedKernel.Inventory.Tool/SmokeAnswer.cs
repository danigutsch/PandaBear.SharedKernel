namespace SharedKernel.Inventory.Tool;

/// <summary>What a service answered to one request, with the status zero for no answer.</summary>
/// <param name="Status">The HTTP status, or zero when the service did not answer within the deadline or the connection failed.</param>
/// <param name="Location">The <c>Location</c> header, or <see langword="null"/> when there was none. A redirect is reported, never followed.</param>
/// <param name="Body">The bounded body as text, or an empty string when there was none or it was larger than the limit.</param>
/// <param name="Cookies">The <c>name=value</c> pair of each cookie that the service set, without its attributes.</param>
internal sealed record SmokeAnswer(int Status, Uri? Location, string Body, IReadOnlyList<string> Cookies)
{
    /// <summary>Gets the answer of a service that did not answer.</summary>
    internal static SmokeAnswer Silent { get; } = new(0, null, string.Empty, []);

    /// <summary>Gets a value indicating whether the status is one of the redirect statuses.</summary>
    internal bool IsRedirect => Status is 301 or 302 or 303 or 307 or 308;
}
