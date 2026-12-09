using System.Net;
using SharedKernel.Testing.Http;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>An in-memory site for link checks: it answers the URLs it was told about, records every request, and does not answer anything else.</summary>
internal sealed class EndpointLinkSite
{
    private readonly Dictionary<string, (int Status, string? Location, string Body)> routes = new(StringComparer.Ordinal);

    /// <summary>Gets each request as <c>METHOD url</c>.</summary>
    internal List<string> Requests { get; } = [];

    /// <summary>Gets the user agent of each request.</summary>
    internal List<string> Agents { get; } = [];

    /// <summary>Makes a URL answer with a status and a body.</summary>
    internal void Answer(string url, int status, string body) => routes[url] = (status, null, body);

    /// <summary>Makes a URL redirect, with <see langword="null"/> for a redirect that has no <c>Location</c>.</summary>
    internal void Redirect(string url, int status, string? location) => routes[url] = (status, location, string.Empty);

    /// <summary>Opens a transport that answers from the routes.</summary>
    internal HttpMessageHandler Open() => new DelegateHttpMessageHandler(request =>
    {
        Requests.Add($"{request.Method} {request.RequestUri}");
        Agents.Add(request.Headers.UserAgent.ToString());
        if (!routes.TryGetValue(request.RequestUri!.AbsoluteUri, out var route))
        {
            throw new HttpRequestException("no route");
        }

        var response = new HttpResponseMessage((HttpStatusCode)route.Status) { Content = new StringContent(route.Body) };
        if (route.Location is not null)
        {
            response.Headers.TryAddWithoutValidation("Location", route.Location);
        }

        return response;
    });
}
