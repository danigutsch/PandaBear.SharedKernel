using System.Net;
using System.Net.Sockets;
using SharedKernel.Testing.Http;

namespace SharedKernel.Testing.Tests;

/// <summary>Tests the raw upload clients, the gated multipart upload and the request lifetime probe against a loopback server.</summary>
public sealed class UploadWireKitTests
{
    private static readonly byte[] Body = [.. Enumerable.Range(0, 64).Select(static i => (byte)i)];

    private readonly CancellationToken ct = TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_chunked_upload_sends_chunks_one_step_at_a_time_and_reads_the_answer()
    {
        // Arrange
        await using var host = await UploadWireHost.Start(ct);
        using var upload = new RawChunkedHttpUpload();

        // Act
        await upload.Start(host.BaseAddress, HttpMethod.Put, "/upload", "Bearer token", "application/octet-stream", ifMatch: "\"1\"", ct);
        await upload.SendChunk(Body.AsMemory(0, 16), ct);
        await host.Probe.WaitForBytes(16);
        await upload.SendRemainingChunks(Body.AsMemory(16), chunkSize: 10, ct);
        var status = await upload.ReadStatusLine(ct);
        await host.Probe.Finished;

        // Assert
        status.ShouldBe("HTTP/1.1 200 OK");
        host.Received.ShouldBe(Body.Length);
        host.Probe.BytesRead.ShouldBe(Body.Length);
        host.Probe.StatusCode.ShouldBe((int)HttpStatusCode.OK);
        host.Probe.LargestRequestedRead.ShouldBeGreaterThan(0);
    }

    [Fact]
    public async Task A_chunked_upload_rejects_a_remote_address_a_line_break_in_a_header_and_an_empty_chunk()
    {
        // Arrange
        using var upload = new RawChunkedHttpUpload();
        var remote = new Uri("http://example.test/");
        Func<Task> notLoopback = () => upload.Start(remote, HttpMethod.Post, "/upload", "t", "text/plain", null, ct);
        Func<Task> lineBreak = () => upload.Start(new Uri("http://127.0.0.1:1/"), HttpMethod.Post, "/upload", "t\r\nX: y", "text/plain", null, ct);
        Func<Task> emptyChunk = () => upload.SendChunk(ReadOnlyMemory<byte>.Empty, ct);
        Func<Task> badSize = () => upload.SendRemainingChunks(Body, 0, ct);

        // Act & Assert
        await notLoopback.ShouldThrow<ArgumentException>();
        await lineBreak.ShouldThrow<ArgumentException>();
        await emptyChunk.ShouldThrow<ArgumentException>();
        await badSize.ShouldThrow<ArgumentOutOfRangeException>();
    }

    [Fact]
    public async Task A_vanished_client_is_observed_as_an_aborted_request()
    {
        // Arrange
        await using var host = await UploadWireHost.Start(ct);
        using var upload = new RawHttpUpload();
        var payload = new MultipartPayload(Body, "application/octet-stream");

        // Act
        await upload.Send(host.BaseAddress, "/upload", "Bearer token", payload, bytesToSend: 20, ct);
        await host.Probe.WaitForBytes(20);
        upload.Abort();
        await host.Probe.Aborted.WaitAsync(TimeSpan.FromSeconds(30), ct);
        await host.ReadFailed.WaitAsync(TimeSpan.FromSeconds(30), ct);

        // Assert
        host.Probe.DisconnectObserved.ShouldBeTrue();
        host.Received.ShouldBe(20);
    }

    [Fact]
    public async Task An_aborted_client_resets_the_connection_instead_of_closing_it_in_order()
    {
        // Arrange
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        using var upload = new RawHttpUpload();
        var payload = new MultipartPayload(Body, "application/octet-stream");
        await upload.Send(new Uri($"http://127.0.0.1:{port}/"), "/upload", "Bearer token", payload, bytesToSend: 20, ct);
        using var accepted = await listener.AcceptTcpClientAsync(ct);
        var stream = accepted.GetStream();
        var buffer = new byte[4096];
        _ = await stream.ReadAsync(buffer, ct);

        // Act
        upload.Abort();
        Func<Task> readUntilEnd = async () =>
        {
            while (await stream.ReadAsync(buffer, ct) > 0)
            {
            }
        };

        // Assert
        var failure = await readUntilEnd.ShouldThrow<IOException>();
        failure.InnerException.ShouldBeOfType<SocketException>().SocketErrorCode.ShouldBe(SocketError.ConnectionReset);
    }

    [Fact]
    public async Task A_raw_upload_reports_the_answer_of_a_body_it_did_not_finish()
    {
        // Arrange
        await using var host = await UploadWireHost.Start(ct);
        using var upload = new RawHttpUpload();
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(host.BaseAddress, "/missing")) { Content = new ByteArrayContent([]) };
        request.Headers.TryAddWithoutValidation("Authorization", "Bearer token");
        request.Headers.TryAddWithoutValidation("If-Match", "*");
        request.Content.Headers.TryAddWithoutValidation("Content-Type", "text/plain");
        await upload.Send(request, Body, 8, ct);

        // Act
        var status = await upload.ReadStatusLine(ct);

        // Assert
        status.ShouldBe("HTTP/1.1 404 Not Found");
    }

    [Fact]
    public async Task A_raw_upload_rejects_a_prefix_longer_than_the_body_and_missing_arguments()
    {
        // Arrange
        using var upload = new RawHttpUpload();
        var baseUri = new Uri("http://127.0.0.1:1/");
        Func<Task> tooLong = async () =>
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(baseUri, "/x")) { Content = new ByteArrayContent([]) };
            await upload.Send(request, Body, Body.Length + 1, ct);
        };
        Func<Task> noPayload = () => upload.Send(baseUri, "/x", "t", null!, 1, ct);
        Func<Task> noRequest = () => upload.Send(null!, Body, 1, ct);

        // Act & Assert
        await tooLong.ShouldThrow<ArgumentOutOfRangeException>();
        await noPayload.ShouldThrow<ArgumentNullException>();
        await noRequest.ShouldThrow<ArgumentNullException>();
    }

    [Fact]
    public async Task A_slow_upload_stays_pending_until_every_chunk_is_released()
    {
        // Arrange
        await using var host = await UploadWireHost.Start(ct);
        using var client = new HttpClient();
        using var form = new MultipartFormDataContent { { MultipartPayload.FilePart(Body, "image/png"), "file", "a.png" } };
        var payload = await MultipartPayload.From(form, ct);
        using var upload = new SlowUpload(client, new Uri(host.BaseAddress, "/upload"), payload, chunkSize: payload.Body.Length / 2 + 1);

        // Act
        upload.Content.ReleaseChunk();
        await host.Probe.WaitForBytes(upload.Content.BytesAfter(1));
        var pendingAfterFirstChunk = upload.Response.IsCompleted;
        upload.Content.ReleaseChunk();
        using var response = await upload.Response;

        // Assert
        pendingAfterFirstChunk.ShouldBeFalse();
        upload.Content.ChunkCount.ShouldBe(2);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        host.Received.ShouldBe(payload.Body.Length);
        payload.ContentType.ShouldStartWith("multipart/form-data; boundary=", StringComparison.Ordinal);
    }

    [Fact]
    public async Task WaitForBytes_fails_with_the_status_when_the_request_finishes_first()
    {
        // Arrange
        await using var host = await UploadWireHost.Start(ct);
        using var client = new HttpClient();
        using var content = new ByteArrayContent(Body);
        using var response = await client.PostAsync(new Uri(host.BaseAddress, "/upload"), content, ct);
        await host.Probe.Finished;
        Func<Task> waitingForMore = () => host.Probe.WaitForBytes(Body.Length * 2);

        // Act
        var failure = await waitingForMore.ShouldThrow<InvalidOperationException>();

        // Assert
        failure.Message.ShouldContain("200", StringComparison.Ordinal);
        host.Probe.PathSuffix.ShouldBe("/upload");
        await host.Probe.Started;
    }

    [Fact]
    public async Task MultipartPayload_rejects_a_missing_form()
    {
        // Arrange
        Func<Task> act = () => MultipartPayload.From(null!, ct);

        // Act & Assert
        await act.ShouldThrow<ArgumentNullException>();
    }
}
