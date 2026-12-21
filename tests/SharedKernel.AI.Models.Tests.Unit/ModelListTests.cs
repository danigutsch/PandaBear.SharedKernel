namespace SharedKernel.AI.Models.Tests.Unit;

/// <summary>Checks which models each provider offers, and what they promise.</summary>
public sealed class ModelListTests
{
    /// <summary>Ollama runs here, so it is free and private. Models from its cloud are left out.</summary>
    [Fact]
    public async Task Ollama_lists_only_models_that_run_here()
    {
        // Arrange
        using var handler = new RoutingHttpMessageHandler();
        handler.Map(HttpMethod.Get, "/api/tags", _ => HttpResponseFactory.Json("""
            {"models":[{"name":"qwen3:8b","model":"qwen3:8b"},{"name":"gemma4:cloud","model":"gemma4:cloud","remote_model":"gemma4","remote_host":"https://ollama.com"},
                       {"name":"renamed:latest","model":"renamed:latest","remote_host":"https://ollama.com"},{"name":"other:31b-cloud","model":"other:31b-cloud"},
                       {"name":"alias:latest","model":"alias:latest","remote_model":"gemma4"}]}
            """));
        handler.Map(HttpMethod.Post, "/api/show", _ => HttpResponseFactory.Json(
            """{"capabilities":["completion","tools"],"model_info":{"general.architecture":"qwen3","qwen3.context_length":40960}}"""));

        // Act
        var models = await TestProviders.Create(TestProviders.Settings(ModelProviderKind.Ollama), handler).ListModels(TestContext.Current.CancellationToken);

        // Assert
        models.ShouldHaveSingleItem().ShouldBe(new ModelOffer("qwen3:8b")
        {
            ContextLength = 40960,
            CallsTools = true,
            IsFree = true,
            Data = DataProtection.ZeroRetention,
            Assurance = DataAssurance.StaysLocal,
        });
        handler.LastRequest.ShouldNotBeNull().Body.ShouldBeJson("""{"model":"qwen3:8b"}""");
    }

    /// <summary>OpenRouter is free only when every price is zero, and strict about retention only where an endpoint keeps nothing at all.</summary>
    [Fact]
    public async Task OpenRouter_tells_price_and_retention_per_model()
    {
        // Arrange
        using var handler = new RoutingHttpMessageHandler();
        handler.Map(HttpMethod.Get, "/api/v1/models", _ => HttpResponseFactory.Json("""
            {"data":[
              {"id":"a/free:free","context_length":100000,"pricing":{"prompt":"0","completion":"0"},"supported_parameters":["tools","temperature"]},
              {"id":"a/paid","context_length":200000,"pricing":{"prompt":"0.0000001","completion":"0.0000004"},"supported_parameters":["temperature"]},
              {"id":"a/fee","context_length":1000,"pricing":{"prompt":"0","completion":"0","request":"0.001"}},
              {"id":"a/varies","context_length":1000,"pricing":{"prompt":"-1","completion":"-1"}},
              {"id":"a/steps","context_length":1000,"pricing":{"prompt":"0","completion":"0","overrides":[{"prompt":"1"}]}}]}
            """));
        handler.Map(HttpMethod.Get, "/api/v1/endpoints/zdr", _ => HttpResponseFactory.Json("""
            {"data":[{"model_id":"a/free:free","tag":"strict/fp8","safety_retention":false},{"model_id":"a/free:free","tag":"keeps","safety_retention":true},
                     {"model_id":"a/paid","tag":"keeps","safety_retention":true}]}
            """));

        // Act
        var models = await TestProviders.Create(TestProviders.Settings(ModelProviderKind.OpenRouter), handler).ListModels(TestContext.Current.CancellationToken);

        // Assert
        models.ShouldHaveCount(5);
        models[0].IsFree.ShouldBeTrue();
        models[0].CallsTools.ShouldBeTrue();
        models[0].ContextLength.ShouldBe(100000);
        models[0].Data.ShouldBe(DataProtection.ZeroRetention);
        models[0].Assurance.ShouldBe(DataAssurance.SentWithRequest);
        models[0].ServersWithoutRetention.ShouldHaveSingleItem().ShouldBe("strict/fp8");
        models[1].CallsTools.ShouldBeFalse();
        models[1].Data.ShouldBe(DataProtection.NoTraining);
        models.Skip(1).ShouldAllSatisfy(model => model.IsFree.ShouldBeFalse());
    }

    /// <summary>OpenRouter reads a name as the start of a name, so a server can stand for another one that keeps prompts.</summary>
    [Fact]
    public async Task OpenRouter_servers_that_stand_for_one_that_keeps_prompts_are_left_out()
    {
        // Arrange
        using var handler = new RoutingHttpMessageHandler();
        handler.Map(HttpMethod.Get, "/api/v1/models", _ => HttpResponseFactory.Json("""{"data":[{"id":"a"},{"id":"b"}]}"""));
        handler.Map(HttpMethod.Get, "/api/v1/endpoints/zdr", _ => HttpResponseFactory.Json("""
            {"data":[{"model_id":"a","tag":"x/fp4","safety_retention":false},{"model_id":"a","tag":"x/fp4/us","safety_retention":true},
                     {"model_id":"a","tag":"y","safety_retention":false},{"model_id":"a","tag":"y","safety_retention":true},
                     {"model_id":"a","tag":"z","safety_retention":false},{"model_id":"a","tag":"z2","safety_retention":true},
                     {"model_id":"b","tag":"y","safety_retention":false},{"model_id":"b","tag":"y/eu","safety_retention":null}]}
            """));

        // Act
        var models = await TestProviders.Create(TestProviders.Settings(ModelProviderKind.OpenRouter), handler).ListModels(TestContext.Current.CancellationToken);

        // Assert
        models[0].ServersWithoutRetention.ShouldBe(["z"]);
        models[1].ServersWithoutRetention.ShouldBeEmpty();
        models[1].Data.ShouldBe(DataProtection.NoTraining);
    }

    /// <summary>Abilities that are not names say nothing.</summary>
    [Fact]
    public async Task Abilities_that_are_not_names_are_ignored()
    {
        // Arrange
        using var handler = TestProviders.Answer("""{"data":[{"id":"a","isFree":true,"pricing":{"prompt":0,"completion":0},"supported_parameters":[1,{},null]}]}""");

        // Act
        var models = await TestProviders.Create(TestProviders.Settings(ModelProviderKind.Kilo), handler).ListModels(TestContext.Current.CancellationToken);

        // Assert
        models.ShouldHaveSingleItem().CallsTools.ShouldBeFalse();
    }

    /// <summary>Kilo promises nothing about free models, and only those work without a key.</summary>
    [Theory]
    [InlineData(null, 1)]
    [InlineData(TestProviders.Key, 3)]
    public async Task Kilo_promises_nothing_about_data(string? key, int expected)
    {
        // Arrange
        using var handler = new RoutingHttpMessageHandler();
        handler.Map(HttpMethod.Get, "/api/v1/models", _ => HttpResponseFactory.Json("""
            {"data":[{"id":"a/free:free","isFree":true,"context_length":9,"pricing":{"prompt":"0","completion":"0"},"supported_parameters":["tools"]},
                     {"id":"a/claims","isFree":true,"pricing":{"prompt":"0.1","completion":"0"}},
                     {"id":"a/paid","isFree":false,"mayTrainOnYourPrompts":false,"pricing":{"prompt":"0","completion":"0"}}]}
            """));
        var settings = new ModelProviderSettings("one", ModelProviderKind.Kilo) { Key = key };

        // Act
        var models = await TestProviders.Create(settings, handler).ListModels(TestContext.Current.CancellationToken);

        // Assert
        models.ShouldHaveCount(expected);
        models[0].ShouldBe(new ModelOffer("a/free:free") { ContextLength = 9, CallsTools = true, IsFree = true });
        models.Skip(1).ShouldAllSatisfy(model => model.IsFree.ShouldBeFalse());
    }

    /// <summary>Z.ai has two free models and says that it does not train on them.</summary>
    [Fact]
    public async Task Zai_lists_its_free_models()
    {
        // Arrange
        using var handler = new RecordingHttpMessageHandler();

        // Act
        var models = await TestProviders.Create(TestProviders.Settings(ModelProviderKind.ZAi), handler).ListModels(TestContext.Current.CancellationToken);

        // Assert
        models.Select(model => model.Id).ShouldBe(["glm-4.7-flash", "glm-4.5-flash"]);
        models.ShouldAllSatisfy(model =>
        {
            model.IsFree.ShouldBeTrue();
            model.CallsTools.ShouldBeTrue();
            model.Data.ShouldBe(DataProtection.NoTraining);
            model.Assurance.ShouldBe(DataAssurance.StatedByProvider);
        });
        handler.Requests.ShouldBeEmpty();
    }

    /// <summary>Cloudflare charges a paid plan for what goes over the allowance, so it is free only on the free plan.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Cloudflare_is_free_only_on_the_free_plan(bool isFreePlan)
    {
        // Arrange
        using var handler = new RecordingHttpMessageHandler();
        var settings = new ModelProviderSettings("one", ModelProviderKind.Cloudflare) { Key = "k", Account = new string('a', 32), IsFreePlan = isFreePlan };

        // Act
        var models = await TestProviders.Create(settings, handler).ListModels(TestContext.Current.CancellationToken);

        // Assert
        models.Select(model => model.Id).ShouldBe(["@cf/openai/gpt-oss-120b", "@cf/zai-org/glm-4.7-flash", "@cf/openai/gpt-oss-20b"]);
        models.ShouldAllSatisfy(model =>
        {
            model.IsFree.ShouldBe(isFreePlan);
            model.CallsTools.ShouldBeTrue();
            model.Data.ShouldBe(DataProtection.ZeroRetention);
            model.Assurance.ShouldBe(DataAssurance.StatedByProvider);
        });
    }

    /// <summary>The models of a custom provider are what its owner declared.</summary>
    [Fact]
    public async Task A_custom_provider_lists_what_was_declared()
    {
        // Arrange
        using var handler = new RecordingHttpMessageHandler();
        var settings = new ModelProviderSettings("one", ModelProviderKind.Custom)
        {
            Address = new Uri("https://models.example/v1"),
            Models = [new ModelOffer("mine") { Data = DataProtection.NoTraining, Assurance = DataAssurance.StaysLocal }, new ModelOffer("other")],
        };

        // Act
        var models = await TestProviders.Create(settings, handler).ListModels(TestContext.Current.CancellationToken);

        // Assert
        models[0].Assurance.ShouldBe(DataAssurance.Declared);
        models[1].Assurance.ShouldBe(DataAssurance.None);
    }

    /// <summary>An answer that is not a list is a failure and not an empty list.</summary>
    [Theory]
    [InlineData("{}")]
    [InlineData("[]")]
    [InlineData("not json")]
    [InlineData("""{"data":[{"name":"no id"}]}""")]
    [InlineData("""{"data":[{"id":"\ud83d"}]}""")]
    public async Task A_broken_list_is_a_failure(string body)
    {
        // Arrange
        using var handler = TestProviders.Answer(body);

        // Act
        var act = async () => await TestProviders.Create(TestProviders.Settings(ModelProviderKind.Kilo), handler).ListModels(TestContext.Current.CancellationToken);

        // Assert
        var exception = await act.ShouldThrow<ModelRequestException>();
        exception.Problem.ShouldBe(ModelProblem.InvalidAnswer);
    }
}
