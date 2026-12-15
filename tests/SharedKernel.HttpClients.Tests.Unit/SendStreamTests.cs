using System.Net;
using System.Net.Http.Headers;
using SharedKernel.Testing;

namespace SharedKernel.HttpClients.Tests.Unit;

/// <summary>Tests the streamed download that hands the success response to the caller.</summary>
[Trait(TestTraitNames.ScopeName, "unit")]
public sealed class SendStreamTests
{
    private const string Octets = "application/octet-stream";
    private static readonly Uri BaseAddress = new("https://api.example.test");
    private static readonly HttpOutcomeMapperTestsJsonContext Json = HttpOutcomeMapperTestsJsonContext.Default;

    [Fact]
    public async Task A_success_hands_the_response_and_the_stream_to_the_caller()
    {
        // Arrange
        using var content = new TrackingStringContent("file", Octets);
        using var handler = new HttpOutcomeMapperTestHandler((_, _) => Task.FromResult(
            new HttpResponseMessage(HttpStatusCode.OK) { Content = content, Headers = { ETag = new EntityTagHeaderValue("\"7\"") } }));
        using var client = new HttpClient(handler, disposeHandler: false) { BaseAddress = BaseAddress };

        // Act
        var outcome = await HttpOutcomeMapper.SendStream(
            client, new HttpRequestMessage(HttpMethod.Post, "/export"), HttpStatusCode.OK, Octets, Json.ContractValidationProblemDto,
            static (message, stream) => new StreamDownload(message, stream), TestContext.Current.CancellationToken);

        // Assert
        outcome.Kind.ShouldBe(HttpOutcomeKind.Succeeded);
        outcome.ETag.ShouldBe("\"7\"");
        using var download = outcome.Value.ShouldNotBeNull();
        using var reader = new StreamReader(download.Body);
        var text = await reader.ReadToEndAsync(TestContext.Current.CancellationToken);
        text.ShouldBe("file");
        download.Response.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task A_success_with_another_media_type_is_unsupported_and_disposes_the_response()
    {
        // Arrange
        using var content = new TrackingStringContent("x", "text/html");
        using var handler = new HttpOutcomeMapperTestHandler((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = content }));
        using var client = new HttpClient(handler, disposeHandler: false) { BaseAddress = BaseAddress };

        // Act
        var outcome = await HttpOutcomeMapper.SendStream(
            client, new HttpRequestMessage(HttpMethod.Get, "/export"), HttpStatusCode.OK, Octets, Json.ContractValidationProblemDto,
            static (message, stream) => new StreamDownload(message, stream), TestContext.Current.CancellationToken);

        // Assert
        outcome.Kind.ShouldBe(HttpOutcomeKind.UnsupportedContentType);
        outcome.StatusCode.ShouldBe(HttpStatusCode.OK);
        content.IsDisposed.ShouldBeTrue();
    }

    [Fact]
    public async Task A_missing_download_is_a_not_found_outcome_and_not_null()
    {
        // Arrange
        using var handler = new HttpOutcomeMapperTestHandler((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound)));
        using var client = new HttpClient(handler, disposeHandler: false) { BaseAddress = BaseAddress };

        // Act
        var outcome = await HttpOutcomeMapper.SendStream(
            client, new HttpRequestMessage(HttpMethod.Get, "/export"), HttpStatusCode.OK, requiredMediaType: null, Json.ContractValidationProblemDto,
            static (message, stream) => new StreamDownload(message, stream), TestContext.Current.CancellationToken);

        // Assert
        outcome.Kind.ShouldBe(HttpOutcomeKind.NotFound);
        outcome.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        outcome.Value.ShouldBeNull();
    }

    [Theory]
    [InlineData(HttpStatusCode.PreconditionFailed, HttpOutcomeKind.PreconditionFailed)]
    [InlineData(HttpStatusCode.PreconditionRequired, HttpOutcomeKind.PreconditionRequired)]
    [InlineData(HttpStatusCode.Conflict, HttpOutcomeKind.Conflict)]
    public async Task A_refusal_keeps_its_kind_and_problem_code(HttpStatusCode status, HttpOutcomeKind kind)
    {
        // Arrange
        using var handler = new HttpOutcomeMapperTestHandler((_, _) => Task.FromResult(
            HttpOutcomeMapperTestResponses.Json(status, """{"code":"some_code"}""", "application/problem+json")));
        using var client = new HttpClient(handler, disposeHandler: false) { BaseAddress = BaseAddress };

        // Act
        var outcome = await HttpOutcomeMapper.SendStream(
            client, new HttpRequestMessage(HttpMethod.Get, "/export"), HttpStatusCode.OK, requiredMediaType: null, Json.ContractValidationProblemDto,
            static (message, stream) => new StreamDownload(message, stream), TestContext.Current.CancellationToken);

        // Assert
        outcome.Kind.ShouldBe(kind);
        outcome.ProblemCode.ShouldBe("some_code");
    }

    [Fact]
    public async Task A_bad_request_keeps_its_validation_errors()
    {
        // Arrange
        using var handler = new HttpOutcomeMapperTestHandler((_, _) => Task.FromResult(HttpOutcomeMapperTestResponses.Json(
            HttpStatusCode.BadRequest, """{"errors":{"since":["Invalid."]}}""", "application/problem+json")));
        using var client = new HttpClient(handler, disposeHandler: false) { BaseAddress = BaseAddress };

        // Act
        var outcome = await HttpOutcomeMapper.SendStream(
            client, new HttpRequestMessage(HttpMethod.Get, "/export"), HttpStatusCode.OK, requiredMediaType: null, Json.ContractValidationProblemDto,
            static (message, stream) => new StreamDownload(message, stream), TestContext.Current.CancellationToken);

        // Assert
        outcome.Kind.ShouldBe(HttpOutcomeKind.ValidationProblem);
        outcome.ValidationErrors.ShouldNotBeNull()["since"].ShouldBe(["Invalid."]);
    }

    [Theory]
    [InlineData(typeof(HttpRequestException), HttpOutcomeKind.TransportFailure)]
    [InlineData(typeof(TimeoutException), HttpOutcomeKind.TimedOut)]
    public async Task A_failed_send_is_an_outcome(Type exceptionType, HttpOutcomeKind kind)
    {
        // Arrange
        using var handler = new HttpOutcomeMapperTestHandler((_, _) => throw (Exception)Activator.CreateInstance(exceptionType)!);
        using var client = new HttpClient(handler, disposeHandler: false) { BaseAddress = BaseAddress };

        // Act
        var outcome = await HttpOutcomeMapper.SendStream(
            client, new HttpRequestMessage(HttpMethod.Get, "/export"), HttpStatusCode.OK, requiredMediaType: null, Json.ContractValidationProblemDto,
            static (message, stream) => new StreamDownload(message, stream), TestContext.Current.CancellationToken);

        // Assert
        outcome.Kind.ShouldBe(kind);
    }

    [Fact]
    public async Task A_canceled_caller_is_rethrown()
    {
        // Arrange
        using var handler = new HttpOutcomeMapperTestHandler((_, token) => Task.FromCanceled<HttpResponseMessage>(token));
        using var client = new HttpClient(handler, disposeHandler: false) { BaseAddress = BaseAddress };
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();

        // Act
        var send = async () => await HttpOutcomeMapper.SendStream(
            client, new HttpRequestMessage(HttpMethod.Get, "/export"), HttpStatusCode.OK, requiredMediaType: null, Json.ContractValidationProblemDto,
            static (message, stream) => new StreamDownload(message, stream), cancellation.Token);

        // Assert
        await send.ShouldThrowAssignableTo<OperationCanceledException>();
    }

    [Fact]
    public async Task A_factory_that_throws_does_not_leak_the_response()
    {
        // Arrange
        using var content = new TrackingStringContent("x", Octets);
        using var handler = new HttpOutcomeMapperTestHandler((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = content }));
        using var client = new HttpClient(handler, disposeHandler: false) { BaseAddress = BaseAddress };

        // Act
        var send = async () => await HttpOutcomeMapper.SendStream<StreamDownload>(
            client, new HttpRequestMessage(HttpMethod.Get, "/export"), HttpStatusCode.OK, requiredMediaType: null, Json.ContractValidationProblemDto,
            static (_, _) => throw new InvalidOperationException("no"), TestContext.Current.CancellationToken);

        // Assert
        await send.ShouldThrow<InvalidOperationException>();
        content.IsDisposed.ShouldBeTrue();
    }

    [Fact]
    public async Task A_factory_that_returns_null_is_refused_and_disposes_the_response()
    {
        // Arrange
        using var content = new TrackingStringContent("x", Octets);
        using var handler = new HttpOutcomeMapperTestHandler((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = content }));
        using var client = new HttpClient(handler, disposeHandler: false) { BaseAddress = BaseAddress };

        // Act
        var send = async () => await HttpOutcomeMapper.SendStream<StreamDownload>(
            client, new HttpRequestMessage(HttpMethod.Get, "/export"), HttpStatusCode.OK, requiredMediaType: null, Json.ContractValidationProblemDto,
            static (_, _) => null!, TestContext.Current.CancellationToken);

        // Assert
        await send.ShouldThrow<InvalidOperationException>();
        content.IsDisposed.ShouldBeTrue();
    }

    [Fact]
    public async Task A_send_requires_its_arguments()
    {
        // Arrange
        using var client = new HttpClient();

        // Act
        var send = async () => await HttpOutcomeMapper.SendStream<StreamDownload>(
            client, new HttpRequestMessage(), HttpStatusCode.OK, requiredMediaType: null, Json.ContractValidationProblemDto, null!,
            TestContext.Current.CancellationToken);

        // Assert
        await send.ShouldThrow<ArgumentNullException>();
    }
}
