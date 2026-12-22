using System.Text.Json;
using System.Text.Json.Nodes;

namespace SharedKernel.AI.Models;

/// <summary>Lists the models of each provider.</summary>
/// <param name="settings">How to reach the provider.</param>
/// <param name="address">Where its API starts.</param>
/// <param name="http">Sends the requests.</param>
internal sealed class ModelCatalog(ModelProviderSettings settings, Uri address, ModelHttp http)
{
    // Z.ai has no list, and its other models cost money.
    private static readonly IReadOnlyList<ModelOffer> ZAiModels = [ZAi("glm-4.7-flash", 200_000), ZAi("glm-4.5-flash", 128_000)];

    /// <summary>Lists the models.</summary>
    /// <exception cref="ModelRequestException">The provider does not give a list.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="ct"/> was canceled.</exception>
    public async Task<IReadOnlyList<ModelOffer>> Read(CancellationToken ct) => settings.Kind switch
    {
        ModelProviderKind.Ollama => await Ollama(ct).ConfigureAwait(false),
        ModelProviderKind.OpenRouter => await OpenRouter(ct).ConfigureAwait(false),
        ModelProviderKind.Kilo => await Kilo(ct).ConfigureAwait(false),
        ModelProviderKind.ZAi => ZAiModels,
        ModelProviderKind.Cloudflare =>
        [
            Cloudflare("@cf/openai/gpt-oss-120b", 128_000), Cloudflare("@cf/zai-org/glm-4.7-flash", 131_072), Cloudflare("@cf/openai/gpt-oss-20b", 128_000),
        ],
        _ => [.. settings.Models.Select(model => model with { Assurance = model.Data is DataProtection.None ? DataAssurance.None : DataAssurance.Declared })],
    };

    /// <summary>Takes from an offer what its provider cannot promise with these settings. The offer can be old, or somebody else can have written it.</summary>
    public static ModelOffer Limit(ModelProviderSettings settings, ModelOffer offer) => settings.Kind switch
    {
        ModelProviderKind.Kilo => offer with { Data = DataProtection.None },
        ModelProviderKind.ZAi => offer with { IsFree = offer.IsFree && ZAiModels.Any(model => model.Id == offer.Id), Data = AtMostNoTraining(offer.Data) },
        ModelProviderKind.Cloudflare => offer with { IsFree = offer.IsFree && settings.IsFreePlan },
        ModelProviderKind.OpenRouter when offer.ServersWithoutRetention.Count is 0 => offer with { Data = AtMostNoTraining(offer.Data) },
        ModelProviderKind.Ollama when IsCloudName(offer.Id) => offer with { IsFree = false, Data = DataProtection.None },
        _ => offer,
    };

    private static DataProtection AtMostNoTraining(DataProtection data) => data > DataProtection.NoTraining ? DataProtection.NoTraining : data;

    private static ModelOffer ZAi(string id, int contextLength) => new(id)
    {
        ContextLength = contextLength,
        CallsTools = true,
        IsFree = true,
        Data = DataProtection.NoTraining,
        Assurance = DataAssurance.StatedByProvider,
    };

    private ModelOffer Cloudflare(string id, int contextLength) => new(id)
    {
        ContextLength = contextLength,
        CallsTools = true,
        IsFree = settings.IsFreePlan,
        Data = DataProtection.ZeroRetention,
        Assurance = DataAssurance.StatedByProvider,
    };

    private async Task<IReadOnlyList<ModelOffer>> Ollama(CancellationToken ct)
    {
        var list = await http.Send(new Uri(address, "../api/tags"), null, ct).ConfigureAwait(false);
        var offers = new List<ModelOffer>();
        foreach (var id in list.Body.RequiredItems("models").Where(RunsHere).Select(model => model.RequiredText("model")))
        {
            var response = await http.Send(new Uri(address, "../api/show"), new JsonObject { ["model"] = id }, ct).ConfigureAwait(false);
            var details = response.Body;
            var information = details.Get("model_info");
            offers.Add(new ModelOffer(id)
            {
                ContextLength = Length(information, $"{information.Text("general.architecture")}.context_length"),
                CallsTools = details.Items("capabilities").Any(capability => capability.Is("tools")),
                IsFree = true,
                Data = DataProtection.ZeroRetention,
                Assurance = DataAssurance.StaysLocal,
            });
        }

        return offers;
    }

    // A model from the cloud of Ollama has the address of that cloud, and by default a name that ends in "cloud".
    private static bool RunsHere(JsonElement model)
        => string.IsNullOrEmpty(model.Text("remote_host")) && string.IsNullOrEmpty(model.Text("remote_model"))
            && !IsCloudName(model.RequiredText("model"));

    private static bool IsCloudName(string id) => id.EndsWith("cloud", StringComparison.OrdinalIgnoreCase);

    private async Task<IReadOnlyList<ModelOffer>> OpenRouter(CancellationToken ct)
    {
        var models = await http.Send(new Uri(address, "models"), null, ct).ConfigureAwait(false);
        var strict = await http.Send(new Uri(address, "endpoints/zdr"), null, ct).ConfigureAwait(false);

        var servers = strict.Body.RequiredItems("data").ToLookup(server => server.Text("model_id"), StringComparer.Ordinal);
        return
        [
            .. models.Body.RequiredItems("data").Select(model => Gateway(model, HasNoPrice(model))).Select(offer =>
            {
                var strictServers = WithoutRetention([.. servers[offer.Id]]);
                return offer with
                {
                    Data = strictServers.Count > 0 ? DataProtection.ZeroRetention : DataProtection.NoTraining,
                    Assurance = DataAssurance.SentWithRequest,
                    ServersWithoutRetention = strictServers,
                };
            }),
        ];
    }

    // Servers with "safety retention" also count as zero retention at OpenRouter, but they can keep prompts.
    // A name in a request also stands for every server whose name goes on after a slash, so none of those can keep prompts either.
    private static List<string> WithoutRetention(IReadOnlyList<JsonElement> servers)
    {
        var strict = servers.ToLookup(server => server.Get("safety_retention").ValueKind is JsonValueKind.False, server => server.RequiredText("tag"));
        return
        [
            .. strict[true].Distinct(StringComparer.Ordinal)
                .Where(tag => !strict[false].Any(other => other == tag || other.StartsWith(tag + "/", StringComparison.Ordinal))),
        ];
    }

    private async Task<IReadOnlyList<ModelOffer>> Kilo(CancellationToken ct)
    {
        var models = await http.Send(new Uri(address, "models"), null, ct).ConfigureAwait(false);
        return
        [
            .. models.Body.RequiredItems("data")
                .Select(model => Gateway(model, model.Get("isFree").ValueKind is JsonValueKind.True && HasNoPrice(model)))
                .Where(offer => offer.IsFree || !string.IsNullOrEmpty(settings.Key)),
        ];
    }

    private static ModelOffer Gateway(JsonElement model, bool isFree) => new(model.RequiredText("id"))
    {
        ContextLength = Length(model, "context_length"),
        CallsTools = model.Items("supported_parameters").Any(parameter => parameter.Is("tools")),
        IsFree = isFree,
    };

    // Prices that depend on something else are lists, and a price that varies is negative. Neither is free.
    private static bool HasNoPrice(JsonElement model)
        => model.Get("pricing") is { ValueKind: JsonValueKind.Object } pricing
            && pricing.Get("prompt").Amount() is 0 && pricing.Get("completion").Amount() is 0
            && pricing.EnumerateObject().All(price => price.Value.Amount() is 0);

    private static int? Length(JsonElement element, string name) => element.Number(name) is > 0 and <= int.MaxValue and var length ? (int)length : null;
}
