using Microsoft.AspNetCore.Http;

namespace SharedKernel.AspNetCore.Consent;

/// <summary>Reads the browser's opt-out signals: Global Privacy Control and Do Not Track.</summary>
internal static class PrivacySignals
{
    /// <summary>Tells whether the request carries <c>Sec-GPC: 1</c> or <c>DNT: 1</c>.</summary>
    /// <param name="request">The request.</param>
    /// <returns><see langword="true"/> when either signal asks not to be tracked.</returns>
    public static bool IsPresent(HttpRequest request) =>
        IsOne(request.Headers["Sec-GPC"].ToString()) || IsOne(request.Headers["DNT"].ToString());

    private static bool IsOne(string value) => string.Equals(value.Trim(), "1", StringComparison.Ordinal);
}
