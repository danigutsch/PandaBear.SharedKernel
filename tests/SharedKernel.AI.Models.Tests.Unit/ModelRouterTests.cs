using System.Net;

namespace SharedKernel.AI.Models.Tests.Unit;

/// <summary>Checks which model gets a request.</summary>
public sealed class ModelRouterTests
{
    private static readonly ChatMessage[] Question = [new(ChatRole.User, "Hi")];

    /// <summary>The preferred model gets the request while it works.</summary>
    [Fact]
    public async Task The_first_model_is_asked()
    {
        // Arrange
        using var first = TestProviders.Answer(RecordedAnswers.ResponsesText);
        using var second = TestProviders.Answer(RecordedAnswers.ResponsesText);
        var source = new FixedModelSource(new ModelCandidate(TestProviders.Custom(first), TestProviders.Model), new ModelCandidate(TestProviders.Custom(second, id: "two"), TestProviders.Model));
        using var router = new ModelRouter(source, TestProviders.Clock());

        // Act
        var answer = await router.GetResponseAsync(Question, null, TestContext.Current.CancellationToken);

        // Assert
        answer.Text.ShouldBe("Hello");
        first.Requests.ShouldHaveCount(1);
        second.Requests.ShouldBeEmpty();
        source.Reports.ShouldBeEmpty();
    }

    /// <summary>After a limit the next model answers, and the first one rests until the limit ends.</summary>
    [Fact]
    public async Task A_limited_model_rests_until_its_limit_ends()
    {
        // Arrange
        var clock = TestProviders.Clock();
        var isLimited = true;
        using var first = new RecordingHttpMessageHandler(_ => isLimited ? TestProviders.Limited(120) : HttpResponseFactory.Json(RecordedAnswers.ResponsesText));
        using var second = TestProviders.Answer(RecordedAnswers.ResponsesText);
        var source = new FixedModelSource(new ModelCandidate(TestProviders.Custom(first, clock: clock), TestProviders.Model), new ModelCandidate(TestProviders.Custom(second, id: "two"), TestProviders.Model));
        using var router = new ModelRouter(source, clock);

        await router.GetResponseAsync(Question, null, TestContext.Current.CancellationToken);
        isLimited = false;

        // Act
        await router.GetResponseAsync(Question, null, TestContext.Current.CancellationToken);

        // Assert
        first.Requests.ShouldHaveCount(1);
        second.Requests.ShouldHaveCount(2);

        clock.Advance(TimeSpan.FromSeconds(120));
        await router.GetResponseAsync(Question, null, TestContext.Current.CancellationToken);

        first.Requests.ShouldHaveCount(2);
        source.Reports.ShouldHaveSingleItem().ShouldBe(new ModelRejection("one", "small-model", ModelProblem.RateLimited, TestProviders.Now.AddSeconds(120)) { ConcernsProvider = true });
    }

    /// <summary>A limit on the account holds for every model of the provider; trying them all would use up more of it.</summary>
    [Fact]
    public async Task A_limit_on_the_account_rests_every_model_of_the_provider()
    {
        // Arrange
        using var handler = new RecordingHttpMessageHandler(_ => TestProviders.Limited(120));
        var provider = TestProviders.Custom(handler);
        var source = new FixedModelSource(new ModelCandidate(provider, TestProviders.Model), new ModelCandidate(provider, TestProviders.Model with { Id = "another" }));
        using var router = new ModelRouter(source, TestProviders.Clock());

        Func<Task> act = async () => await router.GetResponseAsync(Question, null, TestContext.Current.CancellationToken);

        // Act
        var exception = await act.ShouldThrow<NoModelAvailableException>();

        // Assert
        handler.Requests.ShouldHaveCount(1);
        exception.Rejections.ShouldHaveCount(2);
        exception.Rejections.ShouldAllSatisfy(static rejection => rejection.ConcernsProvider.ShouldBeTrue());
        exception.RetryAt.ShouldBe(TestProviders.Now.AddSeconds(120));
    }

    /// <summary>A failure without an end is tried again after a while.</summary>
    [Theory]
    [InlineData(HttpStatusCode.ServiceUnavailable, ModelProblem.Unavailable, 1, false)]
    [InlineData(HttpStatusCode.TooManyRequests, ModelProblem.RateLimited, 1, true)]
    [InlineData(HttpStatusCode.NotFound, ModelProblem.NotOffered, 60, false)]
    [InlineData(HttpStatusCode.Unauthorized, ModelProblem.KeyRefused, 60, true)]
    [InlineData(HttpStatusCode.PaymentRequired, ModelProblem.PaymentRequired, 60, true)]
    public async Task A_failure_without_an_end_is_tried_again_later(HttpStatusCode status, ModelProblem problem, int minutes, bool concernsProvider)
    {
        // Arrange
        using var handler = TestProviders.Answer("{}", status);
        var source = new FixedModelSource(new ModelCandidate(TestProviders.Custom(handler), TestProviders.Model));
        using var router = new ModelRouter(source, TestProviders.Clock());

        Func<Task> act = async () => await router.GetResponseAsync(Question, null, TestContext.Current.CancellationToken);

        // Act
        var exception = await act.ShouldThrow<NoModelAvailableException>();

        // Assert
        exception.Rejections.ShouldHaveSingleItem().ShouldBe(new ModelRejection("one", "small-model", problem, TestProviders.Now.AddMinutes(minutes)) { ConcernsProvider = concernsProvider });
    }

    /// <summary>New settings, such as a corrected key or format, are tried at once.</summary>
    [Theory]
    [InlineData("corrected", ModelFormat.OpenResponses)]
    [InlineData(TestProviders.Key, ModelFormat.ChatCompletions)]
    public async Task A_provider_with_new_settings_does_not_rest(string key, ModelFormat format)
    {
        // Arrange
        using var refused = TestProviders.Answer("{}", HttpStatusCode.Unauthorized);
        using var accepted = TestProviders.Answer(format is ModelFormat.OpenResponses ? RecordedAnswers.ResponsesText : RecordedAnswers.ChatText);
        var clock = TestProviders.Clock();
        var corrected = new ModelProviderSettings("one", ModelProviderKind.Custom)
        {
            Address = new Uri("https://models.example/v1/"),
            Key = key,
            Format = format,
            Models = [TestProviders.Model],
        };
        var before = new FixedModelSource(new ModelCandidate(TestProviders.Custom(refused), TestProviders.Model));
        var after = new FixedModelSource(new ModelCandidate(TestProviders.Create(corrected, accepted), TestProviders.Model));
        var source = new SwitchingModelSource(before, after);
        using var router = new ModelRouter(source, clock);

        // Act
        Func<Task> act = async () => await router.GetResponseAsync(Question, null, TestContext.Current.CancellationToken);

        // Assert
        await act.ShouldThrow<NoModelAvailableException>();
        var answer = await router.GetResponseAsync(Question, null, TestContext.Current.CancellationToken);

        answer.Text.ShouldBe("Hello");
    }

    /// <summary>A request that is wrong in itself is not sent to one model after the other.</summary>
    [Fact]
    public async Task A_refused_request_is_not_tried_elsewhere()
    {
        // Arrange
        using var first = TestProviders.Answer("{}", HttpStatusCode.BadRequest);
        using var second = TestProviders.Answer(RecordedAnswers.ResponsesText);
        var source = new FixedModelSource(new ModelCandidate(TestProviders.Custom(first), TestProviders.Model), new ModelCandidate(TestProviders.Custom(second, id: "two"), TestProviders.Model));
        using var router = new ModelRouter(source, TestProviders.Clock());

        // Act
        Func<Task> act = async () => await router.GetResponseAsync(Question, null, TestContext.Current.CancellationToken);

        // Assert
        var refusal = await act.ShouldThrow<ModelRequestException>();
        refusal.Problem.ShouldBe(ModelProblem.RequestRefused);
        second.Requests.ShouldBeEmpty();
    }

    /// <summary>When nothing follows the rules, nothing is sent and every reason is given.</summary>
    [Fact]
    public async Task Nothing_is_sent_when_nothing_follows_the_rules()
    {
        // Arrange
        using var handler = TestProviders.Answer(RecordedAnswers.ResponsesText);
        var provider = TestProviders.Custom(handler);
        var source = new FixedModelSource(
            new ModelCandidate(provider, new ModelOffer("paid") { CallsTools = true, Data = DataProtection.ZeroRetention }),
            new ModelCandidate(provider, new ModelOffer("open") { CallsTools = true, IsFree = true }),
            new ModelCandidate(provider, TestProviders.Model with { Id = "no-tools", CallsTools = false }))
        {
            Mode = new ModelMode(FreeOnly: true, DataProtection.NoTraining),
        };
        using var router = new ModelRouter(source, TestProviders.Clock());

        Func<Task> act = async () => await router.GetResponseAsync(Question, Conversations.WithTool, TestContext.Current.CancellationToken);

        // Act
        var exception = await act.ShouldThrow<NoModelAvailableException>();

        // Assert
        handler.Requests.ShouldBeEmpty();
        exception.Rejections.Select(rejection => rejection.Problem).ShouldBe([ModelProblem.NotFree, ModelProblem.DataNotProtected, ModelProblem.NoToolCalls]);
        exception.RetryAt.ShouldBeNull();
        source.Reports.ShouldBeEmpty();
    }

    /// <summary>A change of the rules holds for the next request.</summary>
    [Fact]
    public async Task New_rules_hold_at_once()
    {
        // Arrange
        using var handler = TestProviders.Answer(RecordedAnswers.ResponsesText);
        var source = new FixedModelSource(new ModelCandidate(TestProviders.Custom(handler), new ModelOffer("paid")));
        using var router = new ModelRouter(source, TestProviders.Clock());
        await router.GetResponseAsync(Question, null, TestContext.Current.CancellationToken);

        source.Mode = new ModelMode(FreeOnly: true, DataProtection.None);

        // Act
        Func<Task> act = async () => await router.GetResponseAsync(Question, null, TestContext.Current.CancellationToken);

        // Assert
        await act.ShouldThrow<NoModelAvailableException>();
        handler.Requests.ShouldHaveCount(1);
    }

    /// <summary>A provider that charges for a free model is not used again, but its answer is paid for and kept.</summary>
    [Theory]
    [InlineData(true, 1)]
    [InlineData(false, 2)]
    public async Task A_provider_that_charges_is_stopped_when_only_free_models_can_be_used(bool freeOnly, int requests)
    {
        // Arrange
        using var handler = TestProviders.Answer("""{"status":"completed","output":[],"usage":{"cost":0.01}}""");
        var source = new FixedModelSource(new ModelCandidate(TestProviders.Custom(handler), TestProviders.Model)) { Mode = new ModelMode(freeOnly, DataProtection.None) };
        using var router = new ModelRouter(source, TestProviders.Clock());

        await router.GetResponseAsync(Question, null, TestContext.Current.CancellationToken);
        Func<Task> again = async () => await router.GetResponseAsync(Question, null, TestContext.Current.CancellationToken);

        // Act
        if (freeOnly)
        {
            var exception = await again.ShouldThrow<NoModelAvailableException>();
            exception.Rejections.ShouldHaveSingleItem().ShouldBe(new ModelRejection("one", "small-model", ModelProblem.Charged, null) { ConcernsProvider = true });
            source.Reports.ShouldHaveSingleItem().Problem.ShouldBe(ModelProblem.Charged);
        }
        else
        {
            await again();
            source.Reports.ShouldBeEmpty();
        }

        // Assert
        handler.Requests.ShouldHaveCount(requests);
    }

    /// <summary>A failed answer that cost money stops the provider like a good one, or it would be paid for again every minute.</summary>
    [Fact]
    public async Task A_failure_that_cost_money_stops_the_provider()
    {
        // Arrange
        using var charging = TestProviders.Answer("""{"status":"failed","error":{"code":"x"},"usage":{"cost":0.01}}""");
        using var free = TestProviders.Answer(RecordedAnswers.ResponsesText);
        var source = new FixedModelSource(new ModelCandidate(TestProviders.Custom(charging), TestProviders.Model), new ModelCandidate(TestProviders.Custom(free, id: "two"), TestProviders.Model))
        {
            Mode = new ModelMode(FreeOnly: true, DataProtection.None),
        };
        var clock = TestProviders.Clock();
        using var router = new ModelRouter(source, clock);

        var answer = await router.GetResponseAsync(Question, null, TestContext.Current.CancellationToken);
        clock.Advance(TimeSpan.FromDays(1));

        // Act
        await router.GetResponseAsync(Question, null, TestContext.Current.CancellationToken);

        // Assert
        answer.Text.ShouldBe("Hello");
        charging.Requests.ShouldHaveCount(1);
        source.Reports.ShouldHaveSingleItem().ShouldBe(new ModelRejection("one", "small-model", ModelProblem.Charged, null) { ConcernsProvider = true });
    }

    /// <summary>A charge counts only while only free models can be used, and it counts again when that rule returns.</summary>
    [Fact]
    public async Task A_charge_does_not_matter_when_models_can_cost_money()
    {
        // Arrange
        using var handler = TestProviders.Answer("""{"status":"completed","output":[],"usage":{"cost":0.01}}""");
        var source = new FixedModelSource(new ModelCandidate(TestProviders.Custom(handler), TestProviders.Model)) { Mode = new ModelMode(FreeOnly: true, DataProtection.None) };
        using var router = new ModelRouter(source, TestProviders.Clock());
        Func<Task> ask = async () => await router.GetResponseAsync(Question, null, TestContext.Current.CancellationToken);

        await ask();
        source.Mode = TestProviders.Anything;
        await ask();
        source.Mode = new ModelMode(FreeOnly: true, DataProtection.None);

        // Act, Assert
        await ask.ShouldThrow<NoModelAvailableException>();
        handler.Requests.ShouldHaveCount(2);
    }

    /// <summary>Requests can run at the same time. The last failure must neither end a charge nor shorten a limit.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_later_failure_does_not_shorten_the_rest(bool isCharged)
    {
        // Arrange
        using var first = new BlockedAnswer(isCharged
            ? HttpResponseFactory.Json("""{"status":"completed","output":[],"usage":{"cost":0.01}}""")
            : TestProviders.Limited(3600));
        using var second = new BlockedAnswer(TestProviders.Limited(5));
        var answers = new Queue<BlockedAnswer>([first, second]);
        using var handler = new DelegateHttpMessageHandler((_, _) => answers.Dequeue().Response);
        var clock = TestProviders.Clock();
        var source = new FixedModelSource(new ModelCandidate(TestProviders.Custom(handler, clock: clock), TestProviders.Model)) { Mode = new ModelMode(FreeOnly: true, DataProtection.None) };
        using var router = new ModelRouter(source, clock);

        var one = router.GetResponseAsync(Question, null, TestContext.Current.CancellationToken);
        var two = router.GetResponseAsync(Question, null, TestContext.Current.CancellationToken);
        first.Release();
        await Task.WhenAny(one);
        second.Release();
        await Task.WhenAny(two);
        clock.Advance(TimeSpan.FromMinutes(5));
        Func<Task> act = async () => await router.GetResponseAsync(Question, null, TestContext.Current.CancellationToken);

        // Act
        var exception = await act.ShouldThrow<NoModelAvailableException>();

        // Assert
        exception.Rejections.ShouldHaveSingleItem().Problem.ShouldBe(isCharged ? ModelProblem.Charged : ModelProblem.RateLimited);
    }

    /// <summary>What the source knows already is a reason too.</summary>
    [Fact]
    public async Task Reasons_of_the_source_are_passed_on()
    {
        // Arrange
        var known = new ModelRejection("two", "other-model", ModelProblem.Unavailable, TestProviders.Now.AddMinutes(3));
        using var router = new ModelRouter(new FixedModelSource { Rejections = [known] }, TestProviders.Clock());

        Func<Task> act = async () => await router.GetResponseAsync(Question, null, TestContext.Current.CancellationToken);

        // Act
        var exception = await act.ShouldThrow<NoModelAvailableException>();

        // Assert
        exception.Rejections.ShouldHaveSingleItem().ShouldBeSameAs(known);
        exception.RetryAt.ShouldBe(known.RetryAt);
    }

    /// <summary>The caller can see which model answered.</summary>
    [Fact]
    public async Task The_answer_names_the_provider()
    {
        // Arrange
        using var handler = TestProviders.Answer(RecordedAnswers.ResponsesText);
        using var router = new ModelRouter(new FixedModelSource(new ModelCandidate(TestProviders.Custom(handler), TestProviders.Model)), TestProviders.Clock());

        // Act
        var answer = await router.GetResponseAsync(Question, null, TestContext.Current.CancellationToken);

        // Assert
        answer.AdditionalProperties.ShouldNotBeNull()[ModelRouter.ProviderProperty].ShouldBe("one");
    }

    /// <summary>A caller that streams gets the same answer.</summary>
    [Fact]
    public async Task A_stream_holds_the_whole_answer()
    {
        // Arrange
        using var handler = TestProviders.Answer(RecordedAnswers.ResponsesText);
        using var router = new ModelRouter(new FixedModelSource(new ModelCandidate(TestProviders.Custom(handler), TestProviders.Model)), TestProviders.Clock());

        // Act
        var answer = await router.GetStreamingResponseAsync(Question, null, TestContext.Current.CancellationToken).ToChatResponseAsync(TestContext.Current.CancellationToken);

        // Assert
        answer.Text.ShouldBe("Hello");
        router.GetService(typeof(ModelRouter)).ShouldBeSameAs(router);
        router.GetService(typeof(string)).ShouldBeNull();
        router.GetService(typeof(ModelRouter), "key").ShouldBeNull();
    }

    /// <summary>A cost of zero is what a free model has to report.</summary>
    [Fact]
    public async Task A_provider_that_reports_no_cost_goes_on()
    {
        // Arrange
        using var handler = TestProviders.Answer("""{"status":"completed","output":[],"usage":{"cost":0}}""");
        var source = new FixedModelSource(new ModelCandidate(TestProviders.Custom(handler), TestProviders.Model)) { Mode = new ModelMode(FreeOnly: true, DataProtection.None) };
        using var router = new ModelRouter(source, TestProviders.Clock());

        await router.GetResponseAsync(Question, null, TestContext.Current.CancellationToken);

        // Act
        var answer = await router.GetResponseAsync(Question, null, TestContext.Current.CancellationToken);

        // Assert
        answer.AdditionalProperties.ShouldNotBeNull()[ModelProvider.CostProperty].ShouldBe(0m);
        answer.AdditionalProperties[ModelRouter.ProviderProperty].ShouldBe("one");
        source.Reports.ShouldBeEmpty();
    }

    /// <summary>A model that is down rests alone. The others of its provider still answer.</summary>
    [Fact]
    public async Task A_model_that_is_down_rests_alone()
    {
        // Arrange
        using var handler = new RecordingHttpMessageHandler(static request => request.Property("model") == "\"small-model\""
            ? HttpResponseFactory.Json("{}", HttpStatusCode.ServiceUnavailable)
            : HttpResponseFactory.Json(RecordedAnswers.ResponsesText));
        var provider = TestProviders.Custom(handler);
        var source = new FixedModelSource(new ModelCandidate(provider, TestProviders.Model), new ModelCandidate(provider, TestProviders.Model with { Id = "another" }));
        using var router = new ModelRouter(source, TestProviders.Clock());

        await router.GetResponseAsync(Question, null, TestContext.Current.CancellationToken);

        // Act
        await router.GetResponseAsync(Question, null, TestContext.Current.CancellationToken);

        // Assert
        handler.Requests.Select(static request => request.Property("model")).ShouldBe(["\"small-model\"", "\"another\"", "\"another\""]);
    }

    /// <summary>A model that rests for its own failure is still named as resting for the limit of its provider, which lasts for every model.</summary>
    [Fact]
    public async Task The_rest_of_the_provider_is_named_before_the_rest_of_the_model()
    {
        // Arrange
        using var handler = new RecordingHttpMessageHandler(static request => request.Property("model") == "\"small-model\""
            ? HttpResponseFactory.Json("{}", HttpStatusCode.ServiceUnavailable)
            : TestProviders.Limited(120));
        var provider = TestProviders.Custom(handler);
        var source = new FixedModelSource(new ModelCandidate(provider, TestProviders.Model), new ModelCandidate(provider, TestProviders.Model with { Id = "another" }));
        using var router = new ModelRouter(source, TestProviders.Clock());
        Func<Task> ask = async () => await router.GetResponseAsync(Question, null, TestContext.Current.CancellationToken);
        await ask.ShouldThrow<NoModelAvailableException>();

        // Act
        var exception = await ask.ShouldThrow<NoModelAvailableException>();

        // Assert
        handler.Requests.ShouldHaveCount(2);
        exception.Rejections.ShouldHaveCount(2);
        exception.Rejections.ShouldAllSatisfy(static rejection =>
        {
            rejection.Problem.ShouldBe(ModelProblem.RateLimited);
            rejection.ConcernsProvider.ShouldBeTrue();
            rejection.RetryAt.ShouldBe(TestProviders.Now.AddSeconds(120));
        });
    }

    /// <summary>When a limit is reached again after its end, the new end counts.</summary>
    [Fact]
    public async Task A_new_limit_replaces_one_that_ended()
    {
        // Arrange
        var seconds = new Queue<int>([5, 600]);
        using var handler = new RecordingHttpMessageHandler(_ => TestProviders.Limited(seconds.Dequeue()));
        var clock = TestProviders.Clock();
        using var router = new ModelRouter(new FixedModelSource(new ModelCandidate(TestProviders.Custom(handler, clock: clock), TestProviders.Model)), clock);

        // Act
        Func<Task> ask = async () => await router.GetResponseAsync(Question, null, TestContext.Current.CancellationToken);

        // Assert
        await ask.ShouldThrow<NoModelAvailableException>();
        clock.Advance(TimeSpan.FromSeconds(5));
        await ask.ShouldThrow<NoModelAvailableException>();
        clock.Advance(TimeSpan.FromSeconds(60));
        var exception = await ask.ShouldThrow<NoModelAvailableException>();

        handler.Requests.ShouldHaveCount(2);
        exception.RetryAt.ShouldBe(TestProviders.Now.AddSeconds(605));
    }

    /// <summary>An empty list of tools asks for no tools.</summary>
    [Fact]
    public async Task A_model_without_tool_calls_answers_when_no_tool_is_offered()
    {
        // Arrange
        using var handler = TestProviders.Answer(RecordedAnswers.ResponsesText);
        using var router = new ModelRouter(new FixedModelSource(new ModelCandidate(TestProviders.Custom(handler), TestProviders.Model with { CallsTools = false })), TestProviders.Clock());

        // Act
        var answer = await router.GetResponseAsync(Question, new ChatOptions { Tools = [] }, TestContext.Current.CancellationToken);

        // Assert
        answer.Text.ShouldBe("Hello");
    }

    /// <summary>The caller has to wait only for the first model that comes back.</summary>
    [Fact]
    public async Task The_next_try_is_when_the_first_model_comes_back()
    {
        // Arrange
        ModelRejection[] known =
        [
            new("one", "a", ModelProblem.RateLimited, TestProviders.Now.AddMinutes(9)),
            new("two", "b", ModelProblem.Unavailable, TestProviders.Now.AddMinutes(3)),
            new("three", "c", ModelProblem.NotFree, null),
        ];
        using var router = new ModelRouter(new FixedModelSource { Rejections = known }, TestProviders.Clock());

        // Act
        Func<Task> act = async () => await router.GetResponseAsync(Question, null, TestContext.Current.CancellationToken);

        // Assert
        var unavailable = await act.ShouldThrow<NoModelAvailableException>();
        unavailable.RetryAt.ShouldBe(TestProviders.Now.AddMinutes(3));
    }
}
