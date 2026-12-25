using System.Net;

namespace SharedKernel.AI.Models.Tests.Unit;

/// <summary>Checks that failures are told apart without repeating what the provider wrote.</summary>
public sealed class ModelFailureTests
{
    /// <summary>The status tells what to do about a failure.</summary>
    [Theory]
    [InlineData(HttpStatusCode.BadRequest, ModelProblem.RequestRefused)]
    [InlineData(HttpStatusCode.RequestEntityTooLarge, ModelProblem.RequestRefused)]
    [InlineData(HttpStatusCode.UnprocessableEntity, ModelProblem.RequestRefused)]
    [InlineData(HttpStatusCode.Unauthorized, ModelProblem.KeyRefused)]
    [InlineData(HttpStatusCode.Forbidden, ModelProblem.KeyRefused)]
    [InlineData(HttpStatusCode.PaymentRequired, ModelProblem.PaymentRequired)]
    [InlineData(HttpStatusCode.NotFound, ModelProblem.NotOffered)]
    [InlineData(HttpStatusCode.Gone, ModelProblem.NotOffered)]
    [InlineData(HttpStatusCode.TooManyRequests, ModelProblem.RateLimited)]
    [InlineData(HttpStatusCode.InternalServerError, ModelProblem.Unavailable)]
    [InlineData(HttpStatusCode.ServiceUnavailable, ModelProblem.Unavailable)]
    [InlineData(HttpStatusCode.TemporaryRedirect, ModelProblem.Unavailable)]
    public async Task A_status_says_what_is_wrong(HttpStatusCode status, ModelProblem expected)
    {
        // Act
        var exception = await TestProviders.Failure(TestProviders.Settings(ModelProviderKind.Custom), _ => HttpResponseFactory.Json(
            $$$"""{"error":{"code":"some_code","message":"Your key {{{TestProviders.Key}}} and prompt"}}""", status));

        // Assert
        exception.Problem.ShouldBe(expected);
        exception.Status.ShouldBe(status);
        exception.Code.ShouldBe("some_code");
        exception.ToString().ShouldNotContain(TestProviders.Key, StringComparison.Ordinal);
        exception.ToString().ShouldNotContain("prompt", StringComparison.Ordinal);
    }

    /// <summary>A code is passed on only when it looks like one.</summary>
    [Theory]
    [InlineData("""{"error":{"code":"1113"}}""", "1113")]
    [InlineData("""{"error":{"code":404}}""", "404")]
    [InlineData("""{"errors":[{"code":3036,"message":"x"}],"success":false}""", "3036")]
    [InlineData("""{"error":"Rate limit exceeded","error_type":"rate_limit_exceeded"}""", "rate_limit_exceeded")]
    [InlineData("""{"error":{"code":"a sentence with your prompt"}}""", null)]
    [InlineData("""{"error":{"code":null}}""", null)]
    [InlineData("""{"error":{"code":""}}""", null)]
    [InlineData("""{"error":{"code":"a-code-longer-than-any-provider-has-ever-sent-so-it-can-be-anything"}}""", null)]
    [InlineData("""{"error":{"code":"a-code-of-64-characters-is-the-longest-that-is-still-passed-on_."}}""", "a-code-of-64-characters-is-the-longest-that-is-still-passed-on_.")]
    [InlineData("""{"error":{"code":"first"},"errors":[{"code":"second"}],"error_type":"third"}""", "first")]
    [InlineData("""{"errors":[{"code":"second"}],"error_type":"third"}""", "second")]
    [InlineData("<html>", null)]
    [InlineData("", null)]
    public async Task A_code_is_read_from_every_known_shape(string body, string? expected)
    {
        // Act
        var exception = await TestProviders.Failure(TestProviders.Settings(ModelProviderKind.Custom), _ => HttpResponseFactory.Json(body, HttpStatusCode.BadRequest));

        // Assert
        exception.Code.ShouldBe(expected);
    }

    /// <summary>The end of a limit comes from a header. OpenRouter counts in milliseconds.</summary>
    [Theory]
    [InlineData("Retry-After", "120", 120)]
    [InlineData("Retry-After", "Sat, 19 Dec 2026 10:05:00 GMT", 300)]
    [InlineData("X-RateLimit-Reset", "1797674460000", 60)]
    [InlineData("X-RateLimit-Reset", "1797674460", 60)]
    [InlineData("X-RateLimit-Reset", "1", null)]
    [InlineData("X-RateLimit-Reset", "soon", null)]
    [InlineData("Retry-After", "999999999999999999", null)]
    [InlineData("Retry-After", "7776000", 32 * 24 * 60 * 60)]
    [InlineData("Retry-After", "0", null)]
    [InlineData("X-RateLimit-Reset", "100000000000", null)]
    [InlineData("X-RateLimit-Reset", "253402300799999", 32 * 24 * 60 * 60)]
    public async Task The_end_of_a_limit_is_read(string header, string value, int? expectedSeconds)
    {
        // Act
        var exception = await TestProviders.Failure(TestProviders.Settings(ModelProviderKind.Custom), _ =>
        {
            var response = HttpResponseFactory.Json("{}", HttpStatusCode.TooManyRequests);
            response.Headers.TryAddWithoutValidation(header, value);
            return response;
        });

        // Assert
        exception.RetryAt.ShouldBe(expectedSeconds is null ? null : TestProviders.Now.AddSeconds(expectedSeconds.Value));
    }

    /// <summary>The daily allowance of Cloudflare comes back at midnight UTC.</summary>
    [Fact]
    public async Task The_daily_allowance_ends_at_midnight()
    {
        // Act
        var exception = await TestProviders.Failure(TestProviders.Settings(ModelProviderKind.Cloudflare), _ => HttpResponseFactory.Json(
            """{"errors":[{"code":3036}]}""", HttpStatusCode.TooManyRequests));

        // Assert
        exception.Problem.ShouldBe(ModelProblem.RateLimited);
        exception.RetryAt.ShouldBe(new DateTimeOffset(2026, 12, 20, 0, 0, 0, TimeSpan.Zero));
        exception.ConcernsProvider.ShouldBeTrue();
    }

    /// <summary>Some refusals hold for the whole provider. A crowded server behind OpenRouter or Cloudflare does not.</summary>
    [Theory]
    [InlineData(ModelProviderKind.OpenRouter, HttpStatusCode.TooManyRequests, """{"error":{"code":429,"metadata":{"error_type":"rate_limit_exceeded"}}}""", true)]
    [InlineData(ModelProviderKind.OpenRouter, HttpStatusCode.TooManyRequests, """{"error":{"code":429,"metadata":{"provider_code":"x"}}}""", false)]
    [InlineData(ModelProviderKind.Cloudflare, HttpStatusCode.TooManyRequests, """{"errors":[{"code":3040}]}""", false)]
    [InlineData(ModelProviderKind.ZAi, HttpStatusCode.TooManyRequests, """{"error":{"code":"1305"}}""", false)]
    [InlineData(ModelProviderKind.ZAi, HttpStatusCode.TooManyRequests, """{"error":{"code":"1302"}}""", true)]
    [InlineData(ModelProviderKind.Custom, HttpStatusCode.Unauthorized, "{}", true)]
    [InlineData(ModelProviderKind.Custom, HttpStatusCode.Forbidden, "{}", false)]
    [InlineData(ModelProviderKind.Custom, HttpStatusCode.PaymentRequired, "{}", true)]
    [InlineData(ModelProviderKind.Custom, HttpStatusCode.NotFound, "{}", false)]
    [InlineData(ModelProviderKind.Custom, HttpStatusCode.ServiceUnavailable, "{}", false)]
    public async Task A_failure_says_whether_it_holds_for_the_provider(ModelProviderKind kind, HttpStatusCode status, string body, bool expected)
    {
        // Act
        var exception = await TestProviders.Failure(TestProviders.Settings(kind), _ => HttpResponseFactory.Json(body, status));

        // Assert
        exception.ConcernsProvider.ShouldBe(expected);
    }

    /// <summary>Z.ai says with a limit that the account has no money.</summary>
    [Fact]
    public async Task An_empty_account_is_not_a_limit()
    {
        // Act
        var exception = await TestProviders.Failure(TestProviders.Settings(ModelProviderKind.ZAi), _ => HttpResponseFactory.Json(
            """{"error":{"code":"1113"}}""", HttpStatusCode.TooManyRequests));

        // Assert
        exception.Problem.ShouldBe(ModelProblem.PaymentRequired);
    }

    /// <summary>A model that the provider retired must not keep the next one from answering.</summary>
    [Theory]
    [InlineData(ModelProviderKind.ZAi, """{"error":{"code":"1211"}}""")]
    [InlineData(ModelProviderKind.Cloudflare, """{"errors":[{"code":5007}]}""")]
    public async Task A_model_that_is_gone_is_not_a_refused_request(ModelProviderKind kind, string body)
    {
        // Act
        var exception = await TestProviders.Failure(TestProviders.Settings(kind), _ => HttpResponseFactory.Json(body, HttpStatusCode.BadRequest));

        // Assert
        exception.Problem.ShouldBe(ModelProblem.NotOffered);
    }

    /// <summary>The header with the end of the daily limit comes with every answer, so it says nothing about a server that is down.</summary>
    [Fact]
    public async Task A_server_that_is_down_does_not_wait_for_the_end_of_a_limit()
    {
        // Act
        var exception = await TestProviders.Failure(TestProviders.Settings(ModelProviderKind.OpenRouter), _ =>
        {
            var response = HttpResponseFactory.Json("{}", HttpStatusCode.ServiceUnavailable);
            response.Headers.Add("X-RateLimit-Reset", "1797674460000");
            return response;
        });

        // Assert
        exception.Problem.ShouldBe(ModelProblem.Unavailable);
        exception.RetryAt.ShouldBeNull();
    }

    /// <summary>Text with half a character cannot be read, and that is a fault of the answer.</summary>
    [Theory]
    [InlineData(ModelFormat.OpenResponses, HttpStatusCode.OK, """{"status":"completed","output":[{"type":"message","content":[{"type":"output_text","text":"\ud83d"}]}]}""", ModelProblem.InvalidAnswer)]
    [InlineData(ModelFormat.ChatCompletions, HttpStatusCode.OK, """{"choices":[{"message":{"content":"\ud83d"}}]}""", ModelProblem.InvalidAnswer)]
    [InlineData(ModelFormat.ChatCompletions, HttpStatusCode.OK, """{"choices":[{"message":{"content":"x"}}],"usage":{"cost":"\ud83d"}}""", ModelProblem.InvalidAnswer)]
    [InlineData(ModelFormat.OpenResponses, HttpStatusCode.Unauthorized, """{"error":{"code":"\ud83d"}}""", ModelProblem.KeyRefused)]
    public async Task Half_a_character_is_a_failure_of_the_answer(ModelFormat format, HttpStatusCode status, string body, ModelProblem expected)
    {
        // Act
        var exception = await TestProviders.Failure(TestProviders.Settings(ModelProviderKind.Custom, format), _ => HttpResponseFactory.Json(body, status));

        // Assert
        exception.Problem.ShouldBe(expected);
    }

    /// <summary>A client with a time limit of its own ends a request like the provider does.</summary>
    [Fact]
    public async Task The_time_limit_of_the_client_is_not_a_cancellation()
    {
        // Act
        var exception = await TestProviders.Failure(TestProviders.Settings(ModelProviderKind.Custom), _ => throw new TaskCanceledException());

        // Assert
        exception.Problem.ShouldBe(ModelProblem.Unavailable);
    }

    /// <summary>A provider that is reached through this machine must not be reached through a proxy on another one.</summary>
    [Fact]
    public void Requests_to_this_machine_go_past_a_proxy()
    {
        // Arrange
        using var messageHandler = ModelHttp.CreateHandler();

        // Act
        var proxy = new LocalFirstProxy(new WebProxy("http://proxy.example:3128") { BypassList = ["direct"] });

        // Assert
        messageHandler.Proxy.ShouldBeOfType<LocalFirstProxy>();
        proxy.IsBypassed(new Uri("http://localhost:11434/")).ShouldBeTrue();
        proxy.IsBypassed(new Uri("http://127.0.0.1:11434/")).ShouldBeTrue();
        proxy.IsBypassed(new Uri("https://direct.example/")).ShouldBeTrue();
        proxy.IsBypassed(new Uri("https://models.example/")).ShouldBeFalse();
        proxy.GetProxy(new Uri("http://localhost:11434/")).ShouldBeNull();
        proxy.GetProxy(new Uri("https://models.example/")).ShouldBe(new Uri("http://proxy.example:3128"));
    }

    /// <summary>A provider that cannot be reached is unavailable, and the message shows no address.</summary>
    [Fact]
    public async Task A_broken_connection_is_unavailable()
    {
        // Act
        var exception = await TestProviders.Failure(TestProviders.Settings(ModelProviderKind.Custom), _ => throw new HttpRequestException("secret details"));

        // Assert
        exception.Problem.ShouldBe(ModelProblem.Unavailable);
        exception.ToString().ShouldNotContain("secret details", StringComparison.Ordinal);
    }

    /// <summary>An answer without the parts that the format needs is not an empty answer.</summary>
    [Theory]
    [InlineData(ModelFormat.OpenResponses, "{}")]
    [InlineData(ModelFormat.OpenResponses, "[]")]
    [InlineData(ModelFormat.OpenResponses, "not json")]
    [InlineData(ModelFormat.OpenResponses, """{"status":"completed","output":[{"type":"function_call","name":"x"}]}""")]
    [InlineData(ModelFormat.ChatCompletions, "{}")]
    [InlineData(ModelFormat.ChatCompletions, """{"choices":[]}""")]
    [InlineData(ModelFormat.ChatCompletions, """{"choices":[{"finish_reason":"stop"}]}""")]
    [InlineData(ModelFormat.ChatCompletions, """{"choices":[{"message":{"tool_calls":[{"id":"1"}]}}]}""")]
    public async Task A_broken_answer_is_a_failure(ModelFormat format, string body)
    {
        // Act
        var exception = await TestProviders.Failure(TestProviders.Settings(ModelProviderKind.Custom, format), _ => HttpResponseFactory.Json(body));

        // Assert
        exception.Problem.ShouldBe(ModelProblem.InvalidAnswer);
        exception.Message.ShouldBe("The provider gave an answer that does not follow its format.");
    }

    /// <summary>A model that takes too long is unavailable, and a caller who cancels is not told so.</summary>
    [Fact]
    public async Task A_slow_model_runs_into_the_time_limit()
    {
        // Arrange
        var clock = TestProviders.Clock();
        using var handler = new GatedHttpMessageHandler();
        var settings = new ModelProviderSettings("one", ModelProviderKind.Custom)
        {
            Address = new Uri("https://models.example/v1/"),
            Models = [TestProviders.Model],
            Timeout = TimeSpan.FromMinutes(20),
        };
        var provider = TestProviders.Create(settings, handler, clock);

        var answer = provider.Ask(TestProviders.Model, TestProviders.Anything, [new(ChatRole.User, "Hi")], null, TestContext.Current.CancellationToken);

        // Act
        clock.Advance(TimeSpan.FromMinutes(19));

        // Assert
        answer.IsCompleted.ShouldBeFalse();
        clock.Advance(TimeSpan.FromMinutes(2));

        Func<Task> act = async () => await answer;
        var exception = await act.ShouldThrow<ModelRequestException>();
        exception.Problem.ShouldBe(ModelProblem.Unavailable);
    }

    /// <summary>A canceled request is a cancellation and not a failure of the provider.</summary>
    [Fact]
    public async Task A_canceled_request_is_canceled()
    {
        // Arrange
        using var handler = new RecordingHttpMessageHandler();
        using var canceled = new CancellationTokenSource();
        await canceled.CancelAsync();

        // Act
        Func<Task> act = async () => await TestProviders.Custom(handler).Ask(TestProviders.Model, TestProviders.Anything, [new(ChatRole.User, "Hi")], null, canceled.Token);

        // Assert
        await act.ShouldThrowAssignableTo<OperationCanceledException>();
    }

    /// <summary>The client from this package follows no redirects and leaves the time limit to the provider.</summary>
    [Fact]
    public void The_client_follows_no_redirects_and_has_no_time_limit()
    {
        // Arrange
        using var client = ModelProvider.CreateHttpClient();

        // Act
        using var messageHandler = ModelHttp.CreateHandler();

        // Assert
        client.Timeout.ShouldBe(Timeout.InfiniteTimeSpan);
        messageHandler.AllowAutoRedirect.ShouldBeFalse();
    }

    /// <summary>A limit can arrive with a successful status. It rests the model like any other limit.</summary>
    [Theory]
    [InlineData("\"rate_limit_exceeded\"")]
    [InlineData("\"too_many_requests\"")]
    [InlineData("429")]
    public async Task A_limit_in_an_answer_is_a_limit(string code)
    {
        // Act
        var exception = await TestProviders.Failure(TestProviders.Settings(ModelProviderKind.Custom), _ => HttpResponseFactory.Json(
            $$"""{"status":"failed","error":{"code":{{code}}},"output":[]}"""));

        // Assert
        exception.Problem.ShouldBe(ModelProblem.RateLimited);
    }

    /// <summary>A refused key does not start to work by waiting, whatever a proxy says about trying again.</summary>
    [Fact]
    public async Task A_refused_key_has_no_end()
    {
        // Act
        var exception = await TestProviders.Failure(TestProviders.Settings(ModelProviderKind.Custom), _ =>
        {
            var response = HttpResponseFactory.Json("{}", HttpStatusCode.Unauthorized);
            response.Headers.Add("Retry-After", "120");
            return response;
        });

        // Assert
        exception.RetryAt.ShouldBeNull();
    }
}
