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
        using var scenario = HttpOutcomeScenario.Responding(
            () => new HttpResponseMessage(HttpStatusCode.OK) { Content = content, Headers = { ETag = new EntityTagHeaderValue("\"7\"") } },
            BaseAddress);

        // Act
        var outcome = await scenario.Download(HttpMethod.Post, Octets);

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
        using var scenario = HttpOutcomeScenario.Responding(
            () => new HttpResponseMessage(HttpStatusCode.OK) { Content = content },
            BaseAddress);

        // Act
        var outcome = await scenario.Download(HttpMethod.Get, Octets);

        // Assert
        outcome.Kind.ShouldBe(HttpOutcomeKind.UnsupportedContentType);
        outcome.StatusCode.ShouldBe(HttpStatusCode.OK);
        content.IsDisposed.ShouldBeTrue();
    }

    [Fact]
    public async Task A_missing_download_is_a_not_found_outcome_and_not_null()
    {
        // Arrange
        using var scenario = HttpOutcomeScenario.Responding(() => new HttpResponseMessage(HttpStatusCode.NotFound), BaseAddress);

        // Act
        var outcome = await scenario.Download(HttpMethod.Get, requiredMediaType: null);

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
        using var scenario = HttpOutcomeScenario.Responding(
            status, """{"code":"some_code"}""", "application/problem+json", BaseAddress);

        // Act
        var outcome = await scenario.Download(HttpMethod.Get, requiredMediaType: null);

        // Assert
        outcome.Kind.ShouldBe(kind);
        outcome.ProblemCode.ShouldBe("some_code");
    }

    [Fact]
    public async Task A_bad_request_keeps_its_validation_errors()
    {
        // Arrange
        using var scenario = HttpOutcomeScenario.Responding(
            HttpStatusCode.BadRequest, """{"errors":{"since":["Invalid."]}}""", "application/problem+json", BaseAddress);

        // Act
        var outcome = await scenario.Download(HttpMethod.Get, requiredMediaType: null);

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
        using var scenario = HttpOutcomeScenario.Handling(
            (_, _) => throw (Exception)Activator.CreateInstance(exceptionType)!,
            BaseAddress);

        // Act
        var outcome = await scenario.Download(HttpMethod.Get, requiredMediaType: null);

        // Assert
        outcome.Kind.ShouldBe(kind);
    }

    [Fact]
    public async Task A_canceled_caller_is_rethrown()
    {
        // Arrange
        using var scenario = HttpOutcomeScenario.Handling((_, token) => Task.FromCanceled<HttpResponseMessage>(token), BaseAddress);
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();

        // Act
        var send = async () => await scenario.Download(HttpMethod.Get, requiredMediaType: null, cancellation.Token);

        // Assert
        await send.ShouldThrowAssignableTo<OperationCanceledException>();
    }

    [Fact]
    public async Task A_factory_that_throws_does_not_leak_the_response()
    {
        // Arrange
        using var content = new TrackingStringContent("x", Octets);
        using var scenario = HttpOutcomeScenario.Responding(
            () => new HttpResponseMessage(HttpStatusCode.OK) { Content = content },
            BaseAddress);

        // Act
        var send = async () => await HttpOutcomeMapper.SendStream<StreamDownload>(
            scenario.Client, new HttpRequestMessage(HttpMethod.Get, "/export"), HttpStatusCode.OK, requiredMediaType: null, Json.ContractValidationProblemDto,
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
        using var scenario = HttpOutcomeScenario.Responding(
            () => new HttpResponseMessage(HttpStatusCode.OK) { Content = content },
            BaseAddress);

        // Act
        var send = async () => await HttpOutcomeMapper.SendStream<StreamDownload>(
            scenario.Client, new HttpRequestMessage(HttpMethod.Get, "/export"), HttpStatusCode.OK, requiredMediaType: null, Json.ContractValidationProblemDto,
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
