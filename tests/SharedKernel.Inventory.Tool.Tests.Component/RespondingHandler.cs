using System.Net;
using System.Text;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>An HTTP handler that answers each request from a script and records what it was asked.</summary>
/// <param name="answer">Chooses the status and the JSON body of the answer to a request.</param>
internal sealed class RespondingHandler(Func<HttpRequestMessage, (HttpStatusCode Status, string? Body)> answer) : HttpMessageHandler
{
    /// <summary>Gets the method, relative path and body of every request, in order.</summary>
    internal List<(string Method, string Path, string? Body, string? Authorization)> Requests { get; } = [];

    /// <inheritdoc />
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var body = request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
        Requests.Add((request.Method.Method, request.RequestUri!.AbsolutePath, body, request.Headers.Authorization?.ToString()));
        var (status, reply) = answer(request);
        var response = new HttpResponseMessage(status);
        if (reply is not null)
        {
            response.Content = new StringContent(reply, Encoding.UTF8, "application/json");
        }

        return response;
    }
}
