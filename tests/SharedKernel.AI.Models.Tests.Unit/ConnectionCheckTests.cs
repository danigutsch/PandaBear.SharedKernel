using System.Net;

namespace SharedKernel.AI.Models.Tests.Unit;

/// <summary>Checks how a connection is tried out.</summary>
public sealed class ConnectionCheckTests
{
    /// <summary>Where a provider has something to read behind the key, no model is asked.</summary>
    [Theory]
    [InlineData(ModelProviderKind.OpenRouter, "GET", "https://openrouter.ai/api/v1/key")]
    [InlineData(ModelProviderKind.Kilo, "POST", "https://ai-gateway.kilo.ai/api/v1/chat/completions")]
    [InlineData(ModelProviderKind.Ollama, "GET", "http://localhost:11434/api/tags")]
    [InlineData(ModelProviderKind.Custom, "GET", "https://models.example/v1/models")]
    [InlineData(ModelProviderKind.Cloudflare, "GET", "https://api.cloudflare.com/client/v4/accounts/0123456789abcdef0123456789abcdef/ai/models/search?per_page=1")]
    [InlineData(ModelProviderKind.ZAi, "POST", "https://api.z.ai/api/paas/v4/chat/completions")]
    public async Task A_check_asks_for_something_small(ModelProviderKind kind, string method, string address)
    {
        using var handler = TestProviders.Answer("{}");

        await TestProviders.Create(TestProviders.Settings(kind), handler).CheckConnection(TestContext.Current.CancellationToken);

        var request = handler.Requests.ShouldHaveSingleItem();
        request.Method.Method.ShouldBe(method);
        request.Message.RequestUri.ShouldBe(new Uri(address));
    }

    /// <summary>Without a key there is nothing to check but the connection.</summary>
    [Fact]
    public async Task Kilo_without_a_key_is_only_read()
    {
        using var handler = TestProviders.Answer("{}");

        await TestProviders.Create(new("one", ModelProviderKind.Kilo), handler).CheckConnection(TestContext.Current.CancellationToken);

        handler.Requests.ShouldHaveSingleItem().Message.RequestUri.ShouldBe(new Uri("https://ai-gateway.kilo.ai/api/v1/models"));
    }

    /// <summary>An empty key is no key.</summary>
    [Fact]
    public async Task An_empty_key_is_not_sent()
    {
        using var handler = TestProviders.Answer("""{"data":[{"id":"paid"}]}""");

        var models = await TestProviders.Create(new("one", ModelProviderKind.Kilo) { Key = "" }, handler).ListModels(TestContext.Current.CancellationToken);

        models.ShouldBeEmpty();
        handler.LastRequest.ShouldNotBeNull().Message.Headers.Authorization.ShouldBeNull();
    }

    /// <summary>A refused key is told.</summary>
    [Fact]
    public async Task A_refused_key_is_told()
    {
        using var handler = TestProviders.Answer("{}", HttpStatusCode.Unauthorized);

        var act = async () => await TestProviders.Create(TestProviders.Settings(ModelProviderKind.OpenRouter), handler).CheckConnection(TestContext.Current.CancellationToken);

        (await act.ShouldThrow<ModelRequestException>()).Problem.ShouldBe(ModelProblem.KeyRefused);
    }

    /// <summary>Where only a model can check the key, a free one is asked for one word.</summary>
    [Theory]
    [InlineData(ModelProviderKind.Kilo, "kilo-auto/free")]
    [InlineData(ModelProviderKind.ZAi, "glm-4.5-flash")]
    public async Task A_check_asks_a_free_model_for_one_word(ModelProviderKind kind, string model)
    {
        using var handler = TestProviders.Answer("{}");

        await TestProviders.Create(TestProviders.Settings(kind), handler).CheckConnection(TestContext.Current.CancellationToken);

        handler.LastRequest.ShouldNotBeNull().Body.ShouldBeJson($$"""{"model":"{{model}}","messages":[{"role":"user","content":"Say hi."}],"max_tokens":1}""");
    }
}
