using System.CommandLine;
using System.Net;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Implements an independently observable DAV resource store for the operator's HTTP transport.</summary>
internal sealed class WebDavStore(string mutation = "", CancellationTokenSource? caller = null) : HttpMessageHandler
{
    private readonly Dictionary<Uri, byte[]> files = [];
    private bool first = true;
    private int puts;

    /// <summary>Gets the sequence of requests received at this origin.</summary>
    internal List<(string Method, Uri Address, string? Authorization)> Requests { get; } = [];

    /// <summary>Gets the bytes independently retained for each accepted PUT.</summary>
    internal List<byte[]> Written { get; } = [];

    /// <summary>Gets the resource addresses still present in storage.</summary>
    internal IReadOnlyCollection<Uri> Remaining => files.Keys;

    /// <summary>Invokes the CLI with the fixture transport while keeping credential references separate from arguments.</summary>
    internal async Task<(int Exit, string Output, string Error)> Run(string[]? accounts = null, string collection = "https://store.example/dav/",
        double timeout = 5, CancellationToken? token = null)
    {
        using var output = new InvariantStringWriter();
        using var error = new InvariantStringWriter();
        var root = new RootCommand { WebDavCommandLine.Create(() => this, key => key == "UNREADABLE" ? null : "generated:token") };
        var parsed = root.Parse(["webdav", "verify", "--collection", collection, "--timeout", timeout.ToString(System.Globalization.CultureInfo.InvariantCulture),
            .. (accounts ?? ["--account", "test=FIRST"])]);
        var exit = await parsed.InvokeAsync(new InvocationConfiguration { Output = output, Error = error, ProcessTerminationTimeout = null },
            token ?? TestContext.Current.CancellationToken);
        return (exit, output.ToString(), error.ToString());
    }

    /// <inheritdoc />
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var method = request.Method.Method;
        var address = request.RequestUri!;
        Requests.Add((method, address, request.Headers.Authorization?.Parameter));
        if (method == "PROPFIND")
        {
            request.Headers.GetValues("Depth").ShouldBe(["0"]);
            (await request.Content!.ReadAsStringAsync(cancellationToken)).ShouldContain("DAV:", StringComparison.Ordinal);
            return Reply(request.Headers.Authorization is null
                ? mutation switch { "public" => 207, "challenge-error" => throw new HttpRequestException("private"), _ => 401 }
                : mutation == "unauthorized" ? 401 : 207);
        }

        if (method == "PUT")
        {
            puts++;
            request.Headers.IfNoneMatch.ToString().ShouldBe("*");
            if (mutation == "collision" && puts == 1)
            {
                files[address] = "prior"u8.ToArray();
                return Reply(412);
            }

            var bytes = await request.Content!.ReadAsByteArrayAsync(cancellationToken);
            if (mutation == "unknown-foreign" && puts == 1)
            {
                files[address] = "unrelated"u8.ToArray();
                throw new HttpRequestException("lost");
            }

            if (mutation == "denied-put" && puts == 2)
            {
                return Reply(403);
            }

            files.Add(address, bytes);
            Written.Add(bytes);
            return mutation == "lost-put" && puts == 2 ? throw new HttpRequestException("lost") : Reply(201);
        }

        if (method == "MOVE")
        {
            request.Headers.GetValues("Overwrite").ShouldBe(["T"]);
            var target = new Uri(request.Headers.GetValues("Destination").ShouldHaveSingleItem());
            if (mutation == "no-move" || (mutation == "fallback" && files.ContainsKey(target)))
            {
                return Reply(409);
            }

            files[target] = files[address];
            files.Remove(address);
            return mutation == "lost-move" ? throw new HttpRequestException("lost") : Reply(204);
        }

        if (method == "DELETE")
        {
            if (mutation == "delete-interrupted" && files.ContainsKey(address))
            {
                throw new HttpRequestException("private");
            }

            if (mutation == "delete-fails" && files.ContainsKey(address))
            {
                return Reply(503);
            }

            if (mutation != "ignored-delete")
            {
                files.Remove(address);
            }

            return Reply(204);
        }

        method.ShouldBe("GET");
        if (!files.TryGetValue(address, out var stored))
        {
            return Reply(404);
        }

        if (first && puts == 2)
        {
            first = false;
            if (caller is not null)
            {
                await caller.CancelAsync();
                cancellationToken.ThrowIfCancellationRequested();
            }

            return mutation switch
            {
                "stale" => Reply(200, Written[0]),
                "oversize" => Reply(200, [.. stored, 32]),
                "empty" => Reply(200),
                "missing-move" => Reply(404),
                "lost-get" => throw new HttpRequestException("private"),
                "body-error" => Reply(200, new StreamContent(new ThrowingReadStream([120], new IOException("partial response")))),
                "deadline" => throw new TaskCanceledException("request deadline"),
                _ => Reply(200, stored)
            };
        }

        return Reply(200, stored);
    }

    private static HttpResponseMessage Reply(int status, byte[]? body = null) =>
        Reply(status, new ByteArrayContent(body ?? []));

    private static HttpResponseMessage Reply(int status, HttpContent content) => new((HttpStatusCode)status) { Content = content };
}
