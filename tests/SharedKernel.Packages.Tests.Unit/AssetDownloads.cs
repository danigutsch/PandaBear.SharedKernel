using System.Net;

namespace SharedKernel.Packages.Tests.Unit;

/// <summary>Serves release assets by address and records which were requested; an unknown address is not found.</summary>
internal sealed class AssetDownloads : HttpMessageHandler
{
    private readonly Dictionary<string, Func<HttpResponseMessage>> _answers = new(StringComparer.Ordinal);
    private readonly Func<HttpResponseMessage> _notFound = static () => new HttpResponseMessage(HttpStatusCode.NotFound);
    private readonly List<string> _requests = [];

    /// <summary>Gets the file name of each requested address, in request order.</summary>
    public IReadOnlyList<string> Requests => _requests;

    /// <summary>Serves <paramref name="content"/> under a file name.</summary>
    public void Serve(string name, byte[] content) =>
        _answers[name] = () => new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(content) };

    /// <summary>Throws <paramref name="exception"/> for a file name.</summary>
    public void Fail(string name, Exception exception) => _answers[name] = () => throw exception;

    /// <inheritdoc />
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var name = request.RequestUri!.AbsolutePath[1..];
        _requests.Add(name);
        return Task.FromResult(_answers.GetValueOrDefault(name, _notFound)());
    }
}
