using SharedKernel.Privacy;

namespace SharedKernel.AspNetCore.Consent.Tests.Component;

/// <summary>A browser with a cookie jar that sends back every cookie a response set, whatever its <c>Secure</c> flag, and drops the ones it deletes.</summary>
internal sealed class Visitor(HttpClient client, (string Name, string Value)[] headers) : IDisposable
{
    private readonly Dictionary<string, string> _cookies = new(StringComparer.Ordinal);

    /// <summary>Gets the cookie jar.</summary>
    public IReadOnlyDictionary<string, string> Cookies => _cookies;

    /// <summary>Puts a cookie into the jar, as a browser would hold one.</summary>
    /// <param name="name">The name.</param>
    /// <param name="value">The value.</param>
    public void Hold(string name, string value) => _cookies[name] = value;

    /// <summary>Sends a GET.</summary>
    /// <param name="path">The path and query.</param>
    /// <returns>The answer.</returns>
    public async Task<HttpResponseMessage> Get(string path)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(path, UriKind.Relative));
        return await Send(request);
    }

    /// <summary>Reads a GET answer's body.</summary>
    /// <param name="path">The path and query.</param>
    /// <returns>The body.</returns>
    public async Task<string> GetText(string path)
    {
        using var response = await Get(path);
        return await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>Posts a consent form with a valid antiforgery token.</summary>
    /// <param name="action">The endpoint, <c>accept</c>, <c>reject</c> or <c>save</c>.</param>
    /// <param name="returnUrl">The <c>returnUrl</c> field, or <see langword="null"/> for none.</param>
    /// <param name="categories">The categories to save.</param>
    /// <returns>The answer.</returns>
    public async Task<HttpResponseMessage> Decide(string action, string? returnUrl = "/page", params ConsentCategory[] categories)
    {
        var token = await GetText("/token");
        return await PostForm($"/consent/{action}", token, returnUrl, categories);
    }

    /// <summary>Posts a consent form with the given antiforgery token.</summary>
    /// <param name="path">The endpoint path.</param>
    /// <param name="token">The request token, or <see langword="null"/> for none.</param>
    /// <param name="returnUrl">The <c>returnUrl</c> field, or <see langword="null"/> for none.</param>
    /// <param name="categories">The categories to save.</param>
    /// <returns>The answer.</returns>
    public async Task<HttpResponseMessage> PostForm(string path, string? token, string? returnUrl, params ConsentCategory[] categories)
    {
        var fields = new List<KeyValuePair<string, string>>();
        if (token is not null)
        {
            fields.Add(new("__RequestVerificationToken", token));
        }

        if (returnUrl is not null)
        {
            fields.Add(new("returnUrl", returnUrl));
        }

        fields.AddRange(categories.Select(category => new KeyValuePair<string, string>("categories", category.ToString())));
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(path, UriKind.Relative)) { Content = new FormUrlEncodedContent(fields) };
        return await Send(request);
    }

    /// <summary>Posts a body as it is.</summary>
    /// <param name="path">The path.</param>
    /// <param name="content">The body.</param>
    /// <returns>The answer.</returns>
    public async Task<HttpResponseMessage> PostRaw(string path, HttpContent content)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(path, UriKind.Relative)) { Content = content };
        return await Send(request);
    }

    /// <inheritdoc />
    public void Dispose() => client.Dispose();

    private async Task<HttpResponseMessage> Send(HttpRequestMessage request)
    {
        foreach (var (name, value) in headers)
        {
            request.Headers.TryAddWithoutValidation(name, value);
        }

        if (_cookies.Count > 0)
        {
            request.Headers.TryAddWithoutValidation("Cookie", string.Join("; ", _cookies.Select(static cookie => $"{cookie.Key}={cookie.Value}")));
        }

        var response = await client.SendAsync(request, TestContext.Current.CancellationToken);
        if (response.Headers.TryGetValues("Set-Cookie", out var setCookies))
        {
            foreach (var setCookie in setCookies)
            {
                Remember(setCookie);
            }
        }

        return response;
    }

    private void Remember(string setCookie)
    {
        var pair = setCookie.Split(';')[0];
        var separator = pair.IndexOf('=', StringComparison.Ordinal);
        _cookies[Uri.UnescapeDataString(pair[..separator])] = pair[(separator + 1)..];
    }
}
