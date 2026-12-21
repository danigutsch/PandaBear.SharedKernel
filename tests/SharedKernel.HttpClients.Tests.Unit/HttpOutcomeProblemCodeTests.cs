using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;
using System.Text;
using SharedKernel.Testing;

namespace SharedKernel.HttpClients.Tests.Unit;

/// <summary>Tests that an outcome exposes the error code of a failed response, and nothing else of its body.</summary>
[Trait(TestTraitNames.ScopeName, "unit")]
public sealed class HttpOutcomeProblemCodeTests
{
    private const int CodeBodyLimit = 64 * 1024;


    /// <summary>Gets bodies without a usable code.</summary>
    public static TheoryData<string> BodiesWithoutCode => new()
    {
        "",
        "   ",
        "not json",
        """{"code":"already_created" """,
        "null",
        "[]",
        "\"already_created\"",
        "{}",
        """{"Code":"already_created"}""",
        """{"errors":{"code":"already_created"}}""",
        """{"code":null}""",
        """{"code":409}""",
        """{"code":{"code":"already_created"}}""",
        """{"code":["already_created"]}""",
        """{"code":""}""",
        """{"code":" "}""",
        """{"code":"already created"}""",
        """{"code":"already_created\n"}""",
        """{"code":"já_criado"}""",
        """{"code":"\ud800"}""",
        $$"""{"code":"{{new string('a', 129)}}"}""",
        $$"""{"nested":{{new string('[', 100)}}{{new string(']', 100)}},"code":"already_created"}""",
    };

    [Theory]
    [InlineData(HttpStatusCode.Conflict, HttpOutcomeKind.Conflict)]
    [InlineData(HttpStatusCode.NotFound, HttpOutcomeKind.NotFound)]
    [InlineData(HttpStatusCode.Unauthorized, HttpOutcomeKind.Unauthorized)]
    [InlineData(HttpStatusCode.Forbidden, HttpOutcomeKind.Forbidden)]
    [InlineData(HttpStatusCode.PreconditionFailed, HttpOutcomeKind.PreconditionFailed)]
    [InlineData(HttpStatusCode.TooManyRequests, HttpOutcomeKind.UnexpectedStatus)]
    [InlineData(HttpStatusCode.ServiceUnavailable, HttpOutcomeKind.UnexpectedStatus)]
    [InlineData(HttpStatusCode.BadRequest, HttpOutcomeKind.MalformedBody)]
    public async Task A_failed_response_exposes_its_problem_code(HttpStatusCode statusCode, HttpOutcomeKind expectedKind)
    {
        // Arrange
        using var scenario = HttpOutcomeScenario.Responding(
            statusCode,
            """{"title":"Failed","detail":"Secret detail.","code":"already_created"}""",
            "application/problem+json");

        // Act
        var outcome = await scenario.PostWithoutValue("/tours", HttpStatusCode.Created);
        var valued = await scenario.Post("/tours", HttpStatusCode.Created);

        // Assert
        outcome.Kind.ShouldBe(expectedKind);
        outcome.StatusCode.ShouldBe(statusCode);
        outcome.ProblemCode.ShouldBe("already_created");
        valued.Kind.ShouldBe(expectedKind);
        valued.StatusCode.ShouldBe(statusCode);
        valued.ProblemCode.ShouldBe("already_created");
        outcome.ToString().Contains("Secret", StringComparison.Ordinal).ShouldBeFalse();
        valued.ToString().Contains("Secret", StringComparison.Ordinal).ShouldBeFalse();
    }

    [Fact]
    public async Task A_validation_problem_exposes_its_code_next_to_the_field_errors()
    {
        // Arrange
        using var scenario = HttpOutcomeScenario.Responding(
            HttpStatusCode.BadRequest,
            """{"errors":{"name":["Name is required."]},"code":"invalid"}""",
            "application/problem+json");

        // Act
        var outcome = await scenario.PostWithoutValue("/tours", HttpStatusCode.Created);
        var valued = await scenario.Post("/tours", HttpStatusCode.Created);

        // Assert
        outcome.Kind.ShouldBe(HttpOutcomeKind.ValidationProblem);
        outcome.ValidationErrors.ShouldNotBeNull().Count.ShouldBe(1);
        outcome.ProblemCode.ShouldBe("invalid");
        valued.ValidationErrors.ShouldNotBeNull().Count.ShouldBe(1);
        valued.ProblemCode.ShouldBe("invalid");
    }

    [Theory]
    [MemberData(nameof(BodiesWithoutCode))]
    public async Task A_missing_or_malformed_code_is_ignored(string body)
    {
        // Arrange
        using var scenario = HttpOutcomeScenario.Responding(HttpStatusCode.Conflict, body, "application/problem+json");

        // Act
        var outcome = await scenario.PostWithoutValue("/tours", HttpStatusCode.Created);

        // Assert
        outcome.ShouldBe(new HttpOutcome { Kind = HttpOutcomeKind.Conflict, StatusCode = HttpStatusCode.Conflict });
    }

    [Fact]
    public async Task The_longest_code_is_accepted()
    {
        // Arrange
        var code = new string('a', 128);
        using var scenario = HttpOutcomeScenario.Responding(HttpStatusCode.Conflict, $$"""{"code":"{{code}}"}""");

        // Act
        var outcome = await scenario.PostWithoutValue("/tours", HttpStatusCode.Created);

        // Assert
        outcome.ProblemCode.ShouldBe(code);
    }

    [Theory]
    [InlineData(HttpStatusCode.Conflict, "text/html", HttpOutcomeKind.Conflict)]
    [InlineData(HttpStatusCode.Accepted, "application/json", HttpOutcomeKind.UnexpectedStatus)]
    [InlineData(HttpStatusCode.Redirect, "application/json", HttpOutcomeKind.UnexpectedStatus)]
    public async Task A_body_that_cannot_be_a_problem_is_not_read(HttpStatusCode statusCode, string mediaType, HttpOutcomeKind expectedKind)
    {
        // Arrange
        using var responseBody = new TrackingReadStream("""{"code":"already_created"}"""u8.ToArray());
        using var scenario = HttpOutcomeScenario.Responding(
            () => HttpOutcomeMapperTestResponses.Stream(statusCode, responseBody, mediaType));

        // Act
        var outcome = await scenario.PostWithoutValue("/tours", HttpStatusCode.Created);

        // Assert
        outcome.Kind.ShouldBe(expectedKind);
        outcome.ProblemCode.ShouldBeNull();
        responseBody.ShouldBeDisposedUnread();
    }

    [Theory]
    [InlineData(long.MaxValue, CodeBodyLimit)]
    [InlineData(100, 100)]
    [Trait(TestTraitNames.CategoryName, TestTraitValues.SecurityCategory)]
    public async Task An_oversized_body_is_read_only_up_to_the_limit(long clientLimit, int expectedLimit)
    {
        // Arrange
        var oversized = Encoding.UTF8.GetBytes($$"""{"code":"already_created","detail":"{{new string('x', CodeBodyLimit * 2)}}"}""");
        using var responseBody = new TrackingReadStream(oversized);
        using var scenario = HttpOutcomeScenario.Responding(
            () => HttpOutcomeMapperTestResponses.Stream(HttpStatusCode.Conflict, responseBody, "application/problem+json"),
            maxResponseContentBufferSize: Math.Min(clientLimit, int.MaxValue));

        // Act
        var outcome = await scenario.PostWithoutValue("/tours", HttpStatusCode.Created);

        // Assert
        outcome.Kind.ShouldBe(HttpOutcomeKind.Conflict);
        outcome.ProblemCode.ShouldBeNull();
        responseBody.BytesRead.ShouldBe(expectedLimit + 1);
        responseBody.IsDisposed.ShouldBeTrue();
    }

    [Fact]
    public async Task A_body_that_fails_while_it_is_read_keeps_the_status()
    {
        // Arrange
        using var responseBody = new ThrowingReadStream(new IOException("Secret path."));
        using var scenario = HttpOutcomeScenario.Responding(
            () => HttpOutcomeMapperTestResponses.Stream(HttpStatusCode.Conflict, responseBody, "application/problem+json"));

        // Act
        var outcome = await scenario.PostWithoutValue("/tours", HttpStatusCode.Created);

        // Assert
        outcome.ShouldBe(new HttpOutcome { Kind = HttpOutcomeKind.Conflict, StatusCode = HttpStatusCode.Conflict });
    }

    [Fact]
    public async Task A_body_that_stalls_until_the_client_times_out_keeps_the_status()
    {
        // Arrange
        using var responseBody = new BlockingReadStream();
        using var scenario = HttpOutcomeScenario.Responding(
            () => HttpOutcomeMapperTestResponses.Stream(HttpStatusCode.Conflict, responseBody, "application/problem+json"),
            timeout: TimeSpan.FromMilliseconds(100));

        // Act
        var outcome = await scenario.Post("/tours", HttpStatusCode.Created);

        // Assert
        responseBody.ReadStarted.IsCompletedSuccessfully.ShouldBeTrue();
        outcome.ShouldBe(new HttpOutcome<HttpOutcomeMapperTestPayload> { Kind = HttpOutcomeKind.Conflict, StatusCode = HttpStatusCode.Conflict });
        responseBody.IsDisposed.ShouldBeTrue();
    }

    [Fact]
    public async Task Caller_cancellation_while_the_code_is_read_propagates()
    {
        // Arrange
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        using var responseBody = new BlockingReadStream(cts.Cancel);
        using var scenario = HttpOutcomeScenario.Responding(
            () => HttpOutcomeMapperTestResponses.Stream(HttpStatusCode.Conflict, responseBody, "application/problem+json"),
            timeout: TimeSpan.FromMinutes(1));

        // Act
        Func<Task> send = async () => await scenario.PostWithoutValue("/tours", HttpStatusCode.Created, cts.Token);
        var thrown = await send.ShouldThrowAssignableTo<OperationCanceledException>();

        // Assert
        thrown.CancellationToken.ShouldBe(cts.Token);
        responseBody.IsDisposed.ShouldBeTrue();
    }

    [Fact]
    [Trait(TestTraitNames.CategoryName, TestTraitValues.SecurityCategory)]
    public async Task The_code_is_not_recorded_in_telemetry()
    {
        // Arrange
        var code = "code_" + Guid.NewGuid().ToString("N");
        var stopped = new ConcurrentQueue<Activity>();
        var outcomeSource = HttpOutcomeMapper.OutcomeActivitySource;
        using var listener = new ActivityListener
        {
            ShouldListenTo = source => ReferenceEquals(source, outcomeSource),
            Sample = static (ref _) => ActivitySamplingResult.AllDataAndRecorded,
            ActivityStopped = stopped.Enqueue,
        };
        ActivitySource.AddActivityListener(listener);
        using var scenario = HttpOutcomeScenario.Responding(HttpStatusCode.Conflict, $$"""{"code":"{{code}}"}""");

        // Act
        var outcome = await scenario.PostWithoutValue("/tours", HttpStatusCode.Created);

        // Assert
        outcome.ProblemCode.ShouldBe(code);
        stopped.ShouldNotBeEmpty();
        stopped.SelectMany(static activity => activity.TagObjects).Any(tag => Equals(tag.Value, code)).ShouldBeFalse();
    }
}
