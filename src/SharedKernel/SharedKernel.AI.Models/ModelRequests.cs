using System.Globalization;
using System.Text.Json.Nodes;
using Microsoft.Extensions.AI;

namespace SharedKernel.AI.Models;

/// <summary>Writes requests in the format of a provider, adds the fields that make it follow the rules, and reads answers and their cost.</summary>
internal sealed class ModelRequests
{
    private const string LiteLlmCostHeader = "x-litellm-response-cost";

    private readonly ModelProviderSettings _settings;
    private readonly Uri _address;
    private readonly ModelHttp _http;
    private readonly IModelProtocol _protocol;

    /// <summary>Initializes a new instance of the <see cref="ModelRequests"/> class.</summary>
    /// <param name="settings">How to reach the provider.</param>
    /// <param name="address">Where the API starts.</param>
    /// <param name="http">Sends the requests.</param>
    internal ModelRequests(ModelProviderSettings settings, Uri address, ModelHttp http)
    {
        _settings = settings;
        _address = address;
        _http = http;
        var format = settings.Kind is ModelProviderKind.Custom ? settings.Format : ModelProviderPreset.For(settings.Kind).Format;
        _protocol = format is ModelFormat.OpenResponses ? new OpenResponsesProtocol() : new ChatCompletionsProtocol();
    }

    /// <summary>Sends the cheapest request that shows whether the provider accepts the key.</summary>
    internal async Task Check(CancellationToken ct)
    {
        var (path, body) = _settings.Kind switch
        {
            ModelProviderKind.OpenRouter => ("key", null),
            ModelProviderKind.Ollama => ("../api/tags", null),
            ModelProviderKind.Cloudflare => ("../models/search?per_page=1", null),
            ModelProviderKind.ZAi => (_protocol.Path, OneWord("glm-4.5-flash")),
            ModelProviderKind.Kilo when !string.IsNullOrEmpty(_settings.Key) => (_protocol.Path, OneWord("kilo-auto/free")),
            _ => ("models", (JsonObject?)null),
        };
        await _http.Send(new Uri(_address, path), body, ct).ConfigureAwait(false);

        JsonObject OneWord(string model) => _protocol.Write(new ModelCall(
            string.Empty, model, [new ChatMessage(ChatRole.User, "Say hi.")], new ChatOptions { MaxOutputTokens = 1 }));
    }

    /// <summary>Sends a conversation to a model that follows the rules.</summary>
    internal async Task<ChatResponse> Ask(ModelOffer model, ModelMode mode, IReadOnlyList<ChatMessage> messages, ChatOptions? options, CancellationToken ct)
    {
        var call = new ModelCall($"{_settings.Id}/{model.Id}", model.Id, messages, options);
        var request = _protocol.Write(call);
        if (_settings.Kind is ModelProviderKind.OpenRouter && OpenRouterRules(model, mode) is { Count: > 0 } rules)
        {
            request["provider"] = rules;
        }

        var answer = await _http.Send(new Uri(_address, _protocol.Path), request, ct).ConfigureAwait(false);
        decimal? cost = null;
        try
        {
            return JsonReading.Guard(() =>
            {
                cost = Cost(answer);
                var response = _protocol.Read(call, answer.Body);
                if (cost is not null)
                {
                    (response.AdditionalProperties ??= [])[ModelProvider.CostProperty] = cost;
                }

                return response;
            });
        }
        catch (ModelRequestException failure)
        {
            failure.Cost = cost;
            throw;
        }
    }

    private static decimal? Cost(ModelAnswer answer)
    {
        var inBody = answer.Body.Get("usage").Get("cost").Amount();
        decimal? inHeader = answer.Headers.TryGetValues(LiteLlmCostHeader, out var costs)
            && decimal.TryParse(costs.First(), NumberStyles.Float, CultureInfo.InvariantCulture, out var cost) ? cost : null;
        return inBody is null || inHeader > inBody ? inHeader : inBody;
    }

    private static JsonObject OpenRouterRules(ModelOffer model, ModelMode mode)
    {
        var rules = new JsonObject();
        if (mode.FreeOnly)
        {
            rules["max_price"] = new JsonObject { ["prompt"] = 0, ["completion"] = 0, ["request"] = 0 };
        }

        if (mode.Data >= DataProtection.NoTraining)
        {
            rules["data_collection"] = "deny";
        }

        if (mode.Data >= DataProtection.ZeroRetention)
        {
            rules["zdr"] = true;
            rules["only"] = new JsonArray([.. model.ServersWithoutRetention.Select(server => (JsonNode)server)]);
        }

        return rules;
    }
}
