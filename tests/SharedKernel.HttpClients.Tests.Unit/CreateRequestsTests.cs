using System.Net;
using SharedKernel.Testing;

namespace SharedKernel.HttpClients.Tests.Unit;

/// <summary>Tests that a repeated create with a caller-sent identifier reports where the existing record is.</summary>
[Trait(TestTraitNames.ScopeName, "unit")]
public sealed class CreateRequestsTests
{
    private static readonly Uri BaseAddress = new("https://catalog.example.test");
    private static readonly HttpOutcomeMapperTestsJsonContext Json = HttpOutcomeMapperTestsJsonContext.Default;
    private static readonly Guid Id = new("018f2f6e-3b1c-7b6a-8f3e-0a1b2c3d4e5f");

    [Fact]
    public async Task A_repeated_create_returns_the_location_of_the_existing_record()
    {
        // Arrange
        using var handler = new HttpOutcomeMapperTestHandler((_, _) => Task.FromResult(HttpOutcomeMapperTestResponses.Json(
            HttpStatusCode.Conflict,
            """{"title":"Conflict","code":"already_created"}""",
            "application/problem+json")));
        using var client = new HttpClient(handler, disposeHandler: false) { BaseAddress = BaseAddress };
        var ct = TestContext.Current.CancellationToken;

        // Act
        var outcome = await CreateRequests.Send(
            client, new HttpRequestMessage(HttpMethod.Post, "/tours"), Id, Json.ContractValidationProblemDto, ct);

        // Assert
        outcome.Kind.ShouldBe(HttpOutcomeKind.Conflict);
        outcome.ProblemCode.ShouldBe("already_created");
        outcome.Location.ShouldBe(new Uri($"/tours/{Id}", UriKind.Relative));
    }

    [Fact]
    public async Task Another_conflict_has_no_location()
    {
        // Arrange
        using var handler = new HttpOutcomeMapperTestHandler((_, _) => Task.FromResult(HttpOutcomeMapperTestResponses.Json(
            HttpStatusCode.Conflict,
            """{"title":"Conflict","code":"conflict"}""",
            "application/problem+json")));
        using var client = new HttpClient(handler, disposeHandler: false) { BaseAddress = BaseAddress };
        var ct = TestContext.Current.CancellationToken;

        // Act
        var outcome = await CreateRequests.Send(
            client, new HttpRequestMessage(HttpMethod.Post, "/tours"), Id, Json.ContractValidationProblemDto, ct);

        // Assert
        outcome.Kind.ShouldBe(HttpOutcomeKind.Conflict);
        outcome.Location.ShouldBeNull();
    }

    [Fact]
    public async Task A_created_record_is_a_success()
    {
        // Arrange
        using var handler = new HttpOutcomeMapperTestHandler((_, _) => Task.FromResult(HttpOutcomeMapperTestResponses.Empty(HttpStatusCode.Created)));
        using var client = new HttpClient(handler, disposeHandler: false) { BaseAddress = BaseAddress };
        var ct = TestContext.Current.CancellationToken;

        // Act
        var outcome = await CreateRequests.Send(
            client, new HttpRequestMessage(HttpMethod.Post, "/tours"), Id, Json.ContractValidationProblemDto, ct);

        // Assert
        outcome.Kind.ShouldBe(HttpOutcomeKind.Succeeded);
        outcome.StatusCode.ShouldBe(HttpStatusCode.Created);
    }

    [Fact]
    public async Task A_request_without_an_address_is_rejected()
    {
        // Arrange
        using var handler = new HttpOutcomeMapperTestHandler((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.Created)));
        using var client = new HttpClient(handler, disposeHandler: false) { BaseAddress = BaseAddress };
        var ct = TestContext.Current.CancellationToken;
        Func<Task> send = async () => await CreateRequests.Send(client, new HttpRequestMessage(), Id, Json.ContractValidationProblemDto, ct);

        // Act
        var exception = await send.ShouldThrow<ArgumentException>();

        // Assert
        exception.ParamName.ShouldBe("request");
    }

    [Fact]
    public async Task A_collection_address_with_a_trailing_slash_gives_one_slash_before_the_identifier()
    {
        // Arrange
        using var handler = new HttpOutcomeMapperTestHandler((_, _) => Task.FromResult(HttpOutcomeMapperTestResponses.Json(
            HttpStatusCode.Conflict, """{"code":"already_created"}""", "application/problem+json")));
        using var client = new HttpClient(handler, disposeHandler: false) { BaseAddress = BaseAddress };
        var ct = TestContext.Current.CancellationToken;

        // Act
        var outcome = await CreateRequests.Send(
            client, new HttpRequestMessage(HttpMethod.Post, "/tours/"), Id, Json.ContractValidationProblemDto, ct);

        // Assert
        outcome.Location.ShouldBe(new Uri($"/tours/{Id}", UriKind.Relative));
    }

    [Fact]
    public async Task A_created_record_keeps_the_location_that_the_API_sent()
    {
        // Arrange
        using var handler = new HttpOutcomeMapperTestHandler((_, _) => Task.FromResult(
            new HttpResponseMessage(HttpStatusCode.Created) { Headers = { Location = new Uri("/tours/created", UriKind.Relative) } }));
        using var client = new HttpClient(handler, disposeHandler: false) { BaseAddress = BaseAddress };
        var ct = TestContext.Current.CancellationToken;

        // Act
        var outcome = await CreateRequests.Send(
            client, new HttpRequestMessage(HttpMethod.Post, "/tours"), Id, Json.ContractValidationProblemDto, ct);

        // Assert
        outcome.Kind.ShouldBe(HttpOutcomeKind.Succeeded);
        outcome.Location.ShouldBe(new Uri("/tours/created", UriKind.Relative));
    }

    [Fact]
    public async Task A_request_with_a_query_is_rejected()
    {
        // Arrange
        using var client = new HttpClient();
        using var request = new HttpRequestMessage(HttpMethod.Post, "/tours?x=1");
        var ct = TestContext.Current.CancellationToken;
        Func<Task> send = async () => await CreateRequests.Send(client, request, Id, Json.ContractValidationProblemDto, ct);

        // Act
        var exception = await send.ShouldThrow<ArgumentException>();

        // Assert
        exception.ParamName.ShouldBe("request");
    }
}
