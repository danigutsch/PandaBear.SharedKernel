using System.Globalization;
using System.Net;
using Microsoft.Extensions.Time.Testing;

namespace SharedKernel.AI.Models.Tests.Unit;

/// <summary>Creates providers that talk to recorded answers.</summary>
internal static class TestProviders
{
    /// <summary>The key that the tests use.</summary>
    public const string Key = "key-that-must-stay-secret";

    /// <summary>The time at which every test starts.</summary>
    public static readonly DateTimeOffset Now = new(2026, 12, 19, 10, 0, 0, TimeSpan.Zero);

    /// <summary>A model that follows every rule.</summary>
    public static readonly ModelOffer Model = new("small-model")
    {
        CallsTools = true,
        IsFree = true,
        Data = DataProtection.ZeroRetention,
        Assurance = DataAssurance.Declared,
    };

    /// <summary>The loosest rules.</summary>
    public static readonly ModelMode Anything = new(FreeOnly: false, DataProtection.None);

    /// <summary>Creates a clock at <see cref="Now"/>.</summary>
    public static FakeTimeProvider Clock() => new(Now);

    /// <summary>Creates settings that are complete for a provider.</summary>
    public static ModelProviderSettings Settings(ModelProviderKind kind, ModelFormat format = ModelFormat.OpenResponses, string id = "one") => new(id, kind)
    {
        Address = kind switch
        {
            ModelProviderKind.Custom => new Uri("https://models.example/v1/"),
            ModelProviderKind.Ollama => new Uri("http://localhost:11434/v1/"),
            _ => null,
        },
        Key = kind is ModelProviderKind.Ollama ? null : Key,
        Account = kind is ModelProviderKind.Cloudflare ? "0123456789abcdef0123456789abcdef" : null,
        Format = format,
        Models = kind is ModelProviderKind.Custom ? [Model] : [],
    };

    /// <summary>Creates a custom provider.</summary>
    public static ModelProvider Custom(HttpMessageHandler handler, ModelFormat format = ModelFormat.OpenResponses, TimeProvider? clock = null, string id = "one")
        => Create(Settings(ModelProviderKind.Custom, format, id), handler, clock);

    /// <summary>Creates a provider from settings.</summary>
    public static ModelProvider Create(ModelProviderSettings settings, HttpMessageHandler handler, TimeProvider? clock = null)
        => new(settings, new HttpClient(handler), clock ?? Clock());

    /// <summary>Answers every request with the same JSON.</summary>
    public static RecordingHttpMessageHandler Answer(string json, HttpStatusCode status = HttpStatusCode.OK)
        => new(_ => HttpResponseFactory.Json(json, status));

    /// <summary>Answers that a limit is reached.</summary>
    public static HttpResponseMessage Limited(int seconds)
    {
        var response = HttpResponseFactory.Json("{}", HttpStatusCode.TooManyRequests);
        response.Headers.Add("Retry-After", seconds.ToString(CultureInfo.InvariantCulture));
        return response;
    }

    /// <summary>Sends a request that has to fail and returns the failure.</summary>
    public static async Task<ModelRequestException> Failure(ModelProviderSettings settings, Func<CapturedHttpRequest, HttpResponseMessage> respond)
    {
        using var handler = new RecordingHttpMessageHandler(respond);
        var act = async () => await Create(settings, handler).Ask(Model, Anything, [new(ChatRole.User, "Hi")], null, TestContext.Current.CancellationToken);
        return await act.ShouldThrow<ModelRequestException>();
    }
}
