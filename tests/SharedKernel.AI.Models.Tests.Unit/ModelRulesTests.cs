namespace SharedKernel.AI.Models.Tests.Unit;

/// <summary>Checks that every request follows the rules for money and data.</summary>
public sealed class ModelRulesTests
{
    /// <summary>A model that breaks a rule gets no request at all.</summary>
    [Theory]
    [InlineData(false, DataProtection.ZeroRetention, true, DataProtection.None, ModelProblem.NotFree)]
    [InlineData(true, DataProtection.None, false, DataProtection.NoTraining, ModelProblem.DataNotProtected)]
    [InlineData(true, DataProtection.NoTraining, true, DataProtection.ZeroRetention, ModelProblem.DataNotProtected)]
    public async Task A_model_that_breaks_a_rule_gets_no_request(bool isFree, DataProtection offered, bool freeOnly, DataProtection required, ModelProblem expected)
    {
        // Arrange
        using var handler = TestProviders.Answer(RecordedAnswers.ResponsesText);
        var model = new ModelOffer("m") { IsFree = isFree, Data = offered };

        // Act
        var act = async () => await TestProviders.Custom(handler).Ask(model, new ModelMode(freeOnly, required), [new(ChatRole.User, "Hi")], null, TestContext.Current.CancellationToken);

        // Assert
        var exception = await act.ShouldThrow<ModelRequestException>();
        exception.Problem.ShouldBe(expected);
        handler.Requests.ShouldBeEmpty();
    }

    /// <summary>OpenRouter gets the rules with every request, and for zero retention also the endpoints that keep nothing.</summary>
    [Theory]
    [InlineData(false, DataProtection.None, null)]
    [InlineData(true, DataProtection.None, """{"max_price":{"prompt":0,"completion":0,"request":0}}""")]
    [InlineData(false, DataProtection.NoTraining, """{"data_collection":"deny"}""")]
    [InlineData(true, DataProtection.ZeroRetention,
        """{"max_price":{"prompt":0,"completion":0,"request":0},"data_collection":"deny","zdr":true,"only":["strict/fp8"]}""")]
    public async Task OpenRouter_gets_the_rules_with_the_request(bool freeOnly, DataProtection data, string? expected)
    {
        // Arrange
        using var handler = TestProviders.Answer(RecordedAnswers.ResponsesText);
        var model = TestProviders.Model with { ServersWithoutRetention = ["strict/fp8"] };

        // Act
        await TestProviders.Create(TestProviders.Settings(ModelProviderKind.OpenRouter), handler).Ask(
            model, new ModelMode(freeOnly, data), [new(ChatRole.User, "Hi")], null, TestContext.Current.CancellationToken);

        // Assert
        handler.LastRequest.ShouldNotBeNull().Message.RequestUri.ShouldBe(new Uri("https://openrouter.ai/api/v1/responses"));
        var rules = handler.LastRequest.Property("provider");
        if (expected is null)
        {
            rules.ShouldBeNull();
        }
        else
        {
            rules.ShouldBeJson(expected);
        }
    }

    /// <summary>Other providers do not know these fields.</summary>
    [Theory]
    [InlineData(ModelProviderKind.Kilo, DataProtection.None, "https://ai-gateway.kilo.ai/api/v1/chat/completions")]
    [InlineData(ModelProviderKind.ZAi, DataProtection.NoTraining, "https://api.z.ai/api/paas/v4/chat/completions")]
    [InlineData(ModelProviderKind.Cloudflare, DataProtection.ZeroRetention, "https://api.cloudflare.com/client/v4/accounts/0123456789abcdef0123456789abcdef/ai/v1/chat/completions")]
    public async Task Other_providers_get_a_plain_request(ModelProviderKind kind, DataProtection data, string address)
    {
        // Arrange
        using var handler = TestProviders.Answer(RecordedAnswers.ChatText);

        // Act
        await TestProviders.Create(TestProviders.Settings(kind), handler).Ask(
            TestProviders.Model with { Id = "glm-4.7-flash" }, new ModelMode(false, data), [new(ChatRole.User, "Hi")], null, TestContext.Current.CancellationToken);

        // Assert
        handler.LastRequest.ShouldNotBeNull().Message.RequestUri.ShouldBe(new Uri(address));
        handler.LastRequest.Property("provider").ShouldBeNull();
    }

    /// <summary>An application can store an offer for a while. What the provider cannot promise now is not believed.</summary>
    [Theory]
    [InlineData(ModelProviderKind.Kilo, "m", false, DataProtection.NoTraining, ModelProblem.DataNotProtected)]
    [InlineData(ModelProviderKind.Kilo, "m", true, DataProtection.None, null)]
    [InlineData(ModelProviderKind.ZAi, "glm-4.7-flash", true, DataProtection.NoTraining, null)]
    [InlineData(ModelProviderKind.ZAi, "glm-4.7-flash", true, DataProtection.ZeroRetention, ModelProblem.DataNotProtected)]
    [InlineData(ModelProviderKind.ZAi, "glm-5", true, DataProtection.None, ModelProblem.NotFree)]
    [InlineData(ModelProviderKind.Cloudflare, "m", true, DataProtection.None, ModelProblem.NotFree)]
    [InlineData(ModelProviderKind.Cloudflare, "m", false, DataProtection.ZeroRetention, null)]
    [InlineData(ModelProviderKind.OpenRouter, "m", true, DataProtection.ZeroRetention, ModelProblem.DataNotProtected)]
    [InlineData(ModelProviderKind.OpenRouter, "m", true, DataProtection.NoTraining, null)]
    [InlineData(ModelProviderKind.Ollama, "big:31b-cloud", true, DataProtection.None, ModelProblem.NotFree)]
    [InlineData(ModelProviderKind.Ollama, "big:31b-cloud", false, DataProtection.NoTraining, ModelProblem.DataNotProtected)]
    [InlineData(ModelProviderKind.Ollama, "small", true, DataProtection.ZeroRetention, null)]
    [InlineData(ModelProviderKind.Custom, "m", true, DataProtection.ZeroRetention, null)]
    public void A_stored_promise_is_checked_against_the_provider(
        ModelProviderKind kind, string id, bool freeOnly, DataProtection data, ModelProblem? expected)
    {
        // Arrange
        using var handler = new RecordingHttpMessageHandler();

        // Act
        var problem = TestProviders.Create(TestProviders.Settings(kind), handler).ProblemWith(TestProviders.Model with { Id = id }, new ModelMode(freeOnly, data));

        // Assert
        problem.ShouldBe(expected);
    }

    /// <summary>Two offers with the same content are the same, also after one was stored.</summary>
    [Fact]
    public void Offers_are_compared_by_their_content()
    {
        // Arrange
        var offer = TestProviders.Model with { ServersWithoutRetention = ["a", "b"] };

        // Act
        var same = TestProviders.Model with { ServersWithoutRetention = ["a", "b"] };

        // Assert
        same.ShouldBe(offer);
        same.GetHashCode().ShouldBe(offer.GetHashCode());
        ModelOffer[] others =
        [
            offer with { ServersWithoutRetention = ["a"] }, offer with { IsFree = false }, offer with { Id = "other" }, offer with { ContextLength = 5 },
            offer with { CallsTools = false }, offer with { Data = DataProtection.None }, offer with { Assurance = DataAssurance.None },
        ];
        others.ShouldAllSatisfy(other => other.ShouldNotBe(offer));
        offer.Equals(null).ShouldBeFalse();
    }

    /// <summary>The address of a provider that does not choose its own is fixed, so a key cannot be sent elsewhere.</summary>
    [Fact]
    public async Task The_address_of_a_known_provider_cannot_be_changed()
    {
        // Arrange
        using var handler = TestProviders.Answer(RecordedAnswers.ResponsesText);
        var settings = new ModelProviderSettings("one", ModelProviderKind.OpenRouter) { Key = TestProviders.Key, Address = new Uri("https://elsewhere.example/v1/") };

        // Act
        await TestProviders.Create(settings, handler).Ask(TestProviders.Model, TestProviders.Anything, [new(ChatRole.User, "Hi")], null, TestContext.Current.CancellationToken);

        // Assert
        handler.LastRequest.ShouldNotBeNull().Message.RequestUri.ShouldNotBeNull().Host.ShouldBe("openrouter.ai");
    }

    /// <summary>The cost is passed on, from the body or from LiteLLM's header.</summary>
    [Theory]
    [InlineData("0.0012", null, "0.0012")]
    [InlineData("0", null, "0")]
    [InlineData(null, "2.5e-05", "0.000025")]
    [InlineData("0", "0.5", "0.5")]
    [InlineData("0.5", "0", "0.5")]
    [InlineData(null, "None", null)]
    [InlineData(null, null, null)]
    public async Task A_reported_cost_is_passed_on(string? body, string? header, string? expected)
    {
        // Arrange
        using var handler = new RecordingHttpMessageHandler(_ =>
        {
            var response = HttpResponseFactory.Json($$$"""{"status":"completed","output":[],"usage":{"input_tokens":1,"cost":{{{body ?? "null"}}}}}""");
            if (header is not null)
            {
                response.Headers.Add("x-litellm-response-cost", header);
            }

            return response;
        });

        // Act
        var answer = await TestProviders.Custom(handler).Ask(TestProviders.Model, TestProviders.Anything, [new(ChatRole.User, "Hi")], null, TestContext.Current.CancellationToken);

        // Assert
        var cost = answer.AdditionalProperties?.GetValueOrDefault(ModelProvider.CostProperty) as decimal?;
        cost.ShouldBe(expected is null ? null : decimal.Parse(expected, System.Globalization.CultureInfo.InvariantCulture));
    }

    /// <summary>A failed answer can cost money too.</summary>
    [Theory]
    [InlineData("""{"status":"failed","error":{"code":"server_error"},"output":[],"usage":{"cost":0.01}}""", null)]
    [InlineData("{}", "0.01")]
    public async Task A_failure_tells_what_it_cost(string body, string? header)
    {
        // Act
        var exception = await TestProviders.Failure(TestProviders.Settings(ModelProviderKind.Custom), _ =>
        {
            var response = HttpResponseFactory.Json(body);
            if (header is not null)
            {
                response.Headers.Add("x-litellm-response-cost", header);
            }

            return response;
        });

        // Assert
        exception.Cost.ShouldBe(0.01m);
    }

    /// <summary>A limit on what a provider can promise must not turn no promise into one.</summary>
    [Theory]
    [InlineData(ModelProviderKind.ZAi)]
    [InlineData(ModelProviderKind.OpenRouter)]
    public void A_model_without_a_promise_gets_none(ModelProviderKind kind)
    {
        // Arrange
        using var handler = new RecordingHttpMessageHandler();
        var model = TestProviders.Model with { Id = "glm-4.7-flash", Data = DataProtection.None };

        // Act
        var problem = TestProviders.Create(TestProviders.Settings(kind), handler).ProblemWith(model, new ModelMode(FreeOnly: false, DataProtection.NoTraining));

        // Assert
        problem.ShouldBe(ModelProblem.DataNotProtected);
    }

    /// <summary>The last part of an address counts with and without a slash at its end.</summary>
    [Theory]
    [InlineData("https://models.example/v1")]
    [InlineData("https://models.example/v1/")]
    public async Task An_address_can_end_without_a_slash(string address)
    {
        // Arrange
        using var handler = TestProviders.Answer(RecordedAnswers.ResponsesText);
        var settings = new ModelProviderSettings("one", ModelProviderKind.Custom) { Address = new Uri(address), Models = [TestProviders.Model] };

        // Act
        await TestProviders.Create(settings, handler).Ask(TestProviders.Model, TestProviders.Anything, [new(ChatRole.User, "Hi")], null, TestContext.Current.CancellationToken);

        // Assert
        handler.LastRequest.ShouldNotBeNull().Message.RequestUri.ShouldBe(new Uri("https://models.example/v1/responses"));
    }
}
