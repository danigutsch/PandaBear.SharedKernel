using System.Net;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;

namespace SharedKernel.ObjectStorage.S3.Tests.Unit;

/// <summary>An in-process loopback HTTP endpoint that records requests and answers with scripted S3 status codes.</summary>
internal sealed class LoopbackS3Stub : IDisposable
{
    private readonly LoopbackServer server;
    private readonly Queue<HttpStatusCode> scriptedStatuses;
    private readonly Lock gate = new();
    private readonly List<RecordedPutRequest> requests = [];

    /// <summary>Starts listening on a free loopback port.</summary>
    /// <param name="statuses">Statuses for successive requests; requests past the script get 200.</param>
    public LoopbackS3Stub(params HttpStatusCode[] statuses)
    {
        scriptedStatuses = new Queue<HttpStatusCode>(statuses);
        server = LoopbackServer.Start(Serve);
    }

    /// <summary>Gets the endpoint base URI.</summary>
    public Uri BaseUri => server.Origin;

    /// <summary>Gets a snapshot of the requests received so far.</summary>
    public IReadOnlyList<RecordedPutRequest> Requests
    {
        get
        {
            lock (gate)
            {
                return [.. requests];
            }
        }
    }

    /// <inheritdoc />
    public void Dispose() => server.Dispose();

    private async Task Serve(HttpContext context)
    {
        using var body = new MemoryStream();
        await context.Request.Body.CopyToAsync(body, context.RequestAborted);
        var headers = context.Request.Headers
            .ToDictionary(static header => header.Key, static header => header.Value.ToString(), StringComparer.OrdinalIgnoreCase);
        var target = context.Features.GetRequiredFeature<IHttpRequestFeature>().RawTarget;
        HttpStatusCode status;
        lock (gate)
        {
            requests.Add(new RecordedPutRequest(context.Request.Method, target, context.Request.ContentLength ?? -1, headers, body.ToArray()));
            status = scriptedStatuses.Count > 0 ? scriptedStatuses.Dequeue() : HttpStatusCode.OK;
        }

        context.Response.StatusCode = (int)status;
        context.Response.Headers.ETag = "\"stub\"";
        if (status != HttpStatusCode.OK)
        {
            var error = "<?xml version=\"1.0\" encoding=\"UTF-8\"?><Error><Code>InternalError</Code><Message>scripted</Message></Error>"u8.ToArray();
            context.Response.ContentType = "application/xml";
            await context.Response.Body.WriteAsync(error, context.RequestAborted);
        }
    }
}
