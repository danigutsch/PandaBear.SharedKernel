using System.Net;
using System.Text.Json;
using SharedKernel.Testing.Http;
using Xunit.Sdk;

namespace SharedKernel.Testing.Tests;

/// <summary>Tests the HTTP success assertion overloads that accept a user message.</summary>
[TestScope(TestScope.Unit)]
public sealed class HttpSuccessUserMessageOverloadTests
{
    private const string Reason = "A booked tour is returned to its guest.";
    private const string TourJson = """{"id":7,"startCity":"Lisbon"}""";

    private static readonly TourPayload Tour = new(7, "Lisbon");

    [Fact]
    public async Task Status_message_overloads_return_the_response_when_the_status_matches()
    {
        // Arrange
        using var ok = SuccessResponses.Empty(HttpStatusCode.OK);
        using var accepted = SuccessResponses.Empty(HttpStatusCode.Accepted);
        using var noContent = SuccessResponses.Empty(HttpStatusCode.NoContent);
        using var created = SuccessResponses.CreatedJson(TourJson, "/api/tours/7");

        // Act
        var status = await ok.ShouldHaveStatus(HttpStatusCode.OK, Reason, SuccessResponses.Token);
        var okResponse = await ok.ShouldBeOk(Reason, SuccessResponses.Token);
        var acceptedResponse = await accepted.ShouldBeAccepted(Reason, SuccessResponses.Token);
        var noContentResponse = await noContent.ShouldBeNoContent(Reason, SuccessResponses.Token);
        var createdResponse = await created.ShouldBeCreated(Reason, SuccessResponses.Token);

        // Assert
        status.ShouldBeSameAs(ok);
        okResponse.ShouldBeSameAs(ok);
        acceptedResponse.ShouldBeSameAs(accepted);
        noContentResponse.ShouldBeSameAs(noContent);
        createdResponse.ShouldBeSameAs(created);
    }

    [Fact]
    public async Task Status_message_overloads_state_the_reason_before_the_failure()
    {
        // Arrange
        using var notFound = SuccessResponses.Text(HttpStatusCode.NotFound, "missing", "text/plain");
        using var noLocation = SuccessResponses.Empty(HttpStatusCode.Created);
        using var body = SuccessResponses.Text(HttpStatusCode.NoContent, "left over", "text/plain");
        Func<Task> statusAssertion = async () => await notFound.ShouldHaveStatus(HttpStatusCode.OK, Reason, SuccessResponses.Token);
        Func<Task> okAssertion = async () => await notFound.ShouldBeOk(Reason, SuccessResponses.Token);
        Func<Task> acceptedAssertion = async () => await notFound.ShouldBeAccepted(Reason, SuccessResponses.Token);
        Func<Task> createdAssertion = async () => await noLocation.ShouldBeCreated(Reason, SuccessResponses.Token);
        Func<Task> noContentAssertion = async () => await body.ShouldBeNoContent(Reason, SuccessResponses.Token);

        // Act
        var statusFailure = await statusAssertion.ShouldThrow<XunitException>();
        var okFailure = await okAssertion.ShouldThrow<XunitException>();
        var acceptedFailure = await acceptedAssertion.ShouldThrow<XunitException>();
        var createdFailure = await createdAssertion.ShouldThrow<XunitException>();
        var noContentFailure = await noContentAssertion.ShouldThrow<XunitException>();

        // Assert
        statusFailure.Message.ShouldBe(Reason + Environment.NewLine + "Expected HTTP status 200 (OK) but was 404 (NotFound). Body: missing");
        okFailure.Message.ShouldBe(statusFailure.Message);
        acceptedFailure.Message.ShouldBe(Reason + Environment.NewLine + "Expected HTTP status 202 (Accepted) but was 404 (NotFound). Body: missing");
        createdFailure.Message.ShouldBe(Reason + Environment.NewLine + "Expected a Location header but the response has none.");
        noContentFailure.Message.ShouldBe(Reason + Environment.NewLine + "Expected an empty body but it was: left over");
    }

    [Fact]
    public async Task Ok_body_message_overloads_return_the_deserialized_body()
    {
        // Arrange
        using var response = SuccessResponses.Text(HttpStatusCode.OK, TourJson);

        // Act
        var payload = await response.ShouldBeOk<TourPayload>(Reason, SuccessResponses.Token);
        var optionsPayload = await response.ShouldBeOk<TourPayload>(JsonSerializerOptions.Web, Reason, SuccessResponses.Token);
        var typeInfoPayload = await response.ShouldBeOk(TourPayloadJsonContext.Default.TourPayload, Reason, SuccessResponses.Token);

        // Assert
        payload.ShouldBe(Tour);
        optionsPayload.ShouldBe(Tour);
        typeInfoPayload.ShouldBe(Tour);
    }

    [Fact]
    public async Task Ok_body_message_overloads_state_the_reason_before_the_failure()
    {
        // Arrange
        var expected = Reason + Environment.NewLine + "Expected a JSON body but it was empty.";
        using var response = SuccessResponses.Text(HttpStatusCode.OK, string.Empty);
        Func<Task> assertion = async () => await response.ShouldBeOk<TourPayload>(Reason, SuccessResponses.Token);
        Func<Task> optionsAssertion = async () => await response.ShouldBeOk<TourPayload>(JsonSerializerOptions.Web, Reason, SuccessResponses.Token);
        Func<Task> typeInfoAssertion = async () => await response.ShouldBeOk(TourPayloadJsonContext.Default.TourPayload, Reason, SuccessResponses.Token);

        // Act
        var failure = await assertion.ShouldThrow<XunitException>();
        var optionsFailure = await optionsAssertion.ShouldThrow<XunitException>();
        var typeInfoFailure = await typeInfoAssertion.ShouldThrow<XunitException>();

        // Assert
        failure.Message.ShouldBe(expected);
        optionsFailure.Message.ShouldBe(expected);
        typeInfoFailure.Message.ShouldBe(expected);
    }

    [Fact]
    public async Task Created_body_message_overloads_return_the_deserialized_body()
    {
        // Arrange
        using var response = SuccessResponses.CreatedJson(TourJson, "/api/tours/7");

        // Act
        var payload = await response.ShouldBeCreated<TourPayload>(Reason, SuccessResponses.Token);
        var optionsPayload = await response.ShouldBeCreated<TourPayload>(JsonSerializerOptions.Web, Reason, SuccessResponses.Token);
        var typeInfoPayload = await response.ShouldBeCreated(TourPayloadJsonContext.Default.TourPayload, Reason, SuccessResponses.Token);

        // Assert
        payload.ShouldBe(Tour);
        optionsPayload.ShouldBe(Tour);
        typeInfoPayload.ShouldBe(Tour);
    }

    [Fact]
    public async Task Created_body_message_overloads_state_the_reason_before_the_failure()
    {
        // Arrange
        var expected = Reason + Environment.NewLine + "Expected a Location header but the response has none.";
        using var response = SuccessResponses.Text(HttpStatusCode.Created, TourJson);
        Func<Task> assertion = async () => await response.ShouldBeCreated<TourPayload>(Reason, SuccessResponses.Token);
        Func<Task> optionsAssertion = async () => await response.ShouldBeCreated<TourPayload>(JsonSerializerOptions.Web, Reason, SuccessResponses.Token);
        Func<Task> typeInfoAssertion = async () => await response.ShouldBeCreated(TourPayloadJsonContext.Default.TourPayload, Reason, SuccessResponses.Token);

        // Act
        var failure = await assertion.ShouldThrow<XunitException>();
        var optionsFailure = await optionsAssertion.ShouldThrow<XunitException>();
        var typeInfoFailure = await typeInfoAssertion.ShouldThrow<XunitException>();

        // Assert
        failure.Message.ShouldBe(expected);
        optionsFailure.Message.ShouldBe(expected);
        typeInfoFailure.Message.ShouldBe(expected);
    }

    [Fact]
    public async Task File_message_overload_returns_the_bytes_and_states_the_reason_before_a_failure()
    {
        // Arrange
        using var file = SuccessResponses.File("application/pdf", "attachment; filename=tour.pdf", 1, 2, 3);
        using var inline = SuccessResponses.File("application/pdf", "inline", 1, 2, 3);
        Func<Task> inlineAssertion = async () => await inline.ShouldBeFile("application/pdf", "tour.pdf", Reason, SuccessResponses.Token);

        // Act
        var bytes = await file.ShouldBeFile("application/pdf", "tour.pdf", Reason, SuccessResponses.Token);
        var failure = await inlineAssertion.ShouldThrow<XunitException>();

        // Assert
        bytes.ShouldBe([1, 2, 3]);
        failure.Message.ShouldBe(Reason + Environment.NewLine + "Expected Content-Disposition 'attachment' but was 'inline'.");
    }
}
