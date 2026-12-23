using Microsoft.AspNetCore.Http;

namespace SharedKernel.AspNetCore.Localization.Tests.Component;

/// <summary>Records the options of the last cookie written, so a test can read what the response header cannot show.</summary>
internal sealed class RecordingResponseCookies : IResponseCookies
{
    /// <summary>Gets the options of the last cookie appended, or <see langword="null"/> when none was.</summary>
    public CookieOptions? Options { get; private set; }

    /// <inheritdoc/>
    public void Append(string key, string value) => Options = new CookieOptions();

    /// <inheritdoc/>
    public void Append(string key, string value, CookieOptions options) => Options = options;

    /// <inheritdoc/>
    public void Append(ReadOnlySpan<KeyValuePair<string, string>> keyValuePairs, CookieOptions options) => Options = options;

    /// <inheritdoc/>
    public void Delete(string key)
    {
    }

    /// <inheritdoc/>
    public void Delete(string key, CookieOptions options)
    {
    }
}
