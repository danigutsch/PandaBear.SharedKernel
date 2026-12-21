using Microsoft.Extensions.AI;

namespace SharedKernel.AI.Models;

/// <summary>Lists the models of a provider and sends requests to them.</summary>
public sealed class ModelProvider
{
    /// <summary>The key in <see cref="ChatResponse.AdditionalProperties"/> that holds the cost in US dollars as a <see cref="decimal"/>, when the provider reports it.</summary>
    public const string CostProperty = "cost";

    private readonly ModelCatalog _catalog;
    private readonly ModelRequests _requests;

    /// <summary>Initializes a new instance of the <see cref="ModelProvider"/> class.</summary>
    /// <param name="settings">How to reach the provider.</param>
    /// <param name="client">The client from <see cref="CreateHttpClient"/>, or one that also follows no redirects. It stays owned by the caller.</param>
    /// <param name="clock">Measures the time limit and tells when a limit ends.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The settings have a problem.</exception>
    public ModelProvider(ModelProviderSettings settings, HttpClient client, TimeProvider clock)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(client);
        ArgumentNullException.ThrowIfNull(clock);
        if (settings.Problems() is { Count: > 0 } problems)
        {
            throw new ArgumentException($"The settings have a problem: {string.Join(", ", problems)}.", nameof(settings));
        }

        Settings = settings;
        var address = AddressOf(settings);
        var http = new ModelHttp(settings, client, clock);
        _catalog = new ModelCatalog(settings, address, http);
        _requests = new ModelRequests(settings, address, http);
    }

    /// <summary>Gets how the provider is reached.</summary>
    public ModelProviderSettings Settings { get; }

    /// <summary>Creates a client that follows no redirects, so that prompts and keys go nowhere else, and leaves the time limit to the provider.</summary>
    /// <returns>The client. The caller disposes it.</returns>
    public static HttpClient CreateHttpClient()
        => new(ModelHttp.CreateHandler()) { Timeout = Timeout.InfiniteTimeSpan };

    /// <summary>Lists the models. The provider decides the order.</summary>
    /// <param name="ct">Cancels the request.</param>
    /// <returns>The models that can be used in some mode.</returns>
    /// <exception cref="ModelRequestException">The provider does not give a list.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="ct"/> was canceled.</exception>
    public async Task<IReadOnlyList<ModelOffer>> ListModels(CancellationToken ct)
    {
        try
        {
            return await _catalog.Read(ct).ConfigureAwait(false);
        }
        catch (InvalidOperationException)
        {
            // WHY: A text in the list cannot be read.
            throw JsonReading.Invalid();
        }
    }

    /// <summary>
    /// Checks that the provider answers and accepts the key. Z.ai and Kilo show nothing that depends on the key, so a free model writes one word there.
    /// </summary>
    /// <param name="ct">Cancels the request.</param>
    /// <returns>A task that ends when the provider accepted the key.</returns>
    /// <exception cref="ModelRequestException">The provider does not answer or refuses the key.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="ct"/> was canceled.</exception>
    public async Task CheckConnection(CancellationToken ct)
    {
        await _requests.Check(ct).ConfigureAwait(false);
    }

    /// <summary>
    /// Finds the first reason why a model cannot be used under the rules. An offer that was stored is not believed further than the provider goes now.
    /// </summary>
    /// <param name="model">The model.</param>
    /// <param name="mode">The rules.</param>
    /// <returns>The reason, or <see langword="null"/> when the model follows them.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    public ModelProblem? ProblemWith(ModelOffer model, ModelMode mode)
    {
        ArgumentNullException.ThrowIfNull(model);

        return ModelCatalog.Limit(Settings, model).ProblemWith(mode);
    }

    /// <summary>Sends a request to a model, with the fields that make the provider follow the rules.</summary>
    /// <param name="model">A model from <see cref="ListModels"/>. Read the list often, because prices change and only OpenRouter takes a limit on the price.</param>
    /// <param name="mode">The rules.</param>
    /// <param name="messages">The conversation.</param>
    /// <param name="options">The tools, instructions and limits. An option that the format cannot carry is refused.</param>
    /// <param name="ct">Cancels the request.</param>
    /// <returns>The answer.</returns>
    /// <exception cref="ArgumentNullException">A required argument is <see langword="null"/>.</exception>
    /// <exception cref="NotSupportedException">The conversation or the options hold something that the format cannot carry.</exception>
    /// <exception cref="ModelRequestException">The model does not follow the rules, in which case nothing is sent, or the request failed.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="ct"/> was canceled.</exception>
    public async Task<ChatResponse> Ask(ModelOffer model, ModelMode mode, IEnumerable<ChatMessage> messages, ChatOptions? options, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(mode);
        ArgumentNullException.ThrowIfNull(messages);
        if (ProblemWith(model, mode) is { } problem)
        {
            throw new ModelRequestException("The model does not follow the rules, so nothing was sent.") { Problem = problem };
        }

        return await _requests.Ask(model, mode, [.. messages], options, ct).ConfigureAwait(false);
    }

    private static Uri AddressOf(ModelProviderSettings settings)
    {
        if (settings.Kind is ModelProviderKind.Cloudflare)
        {
            return new Uri(ModelProviderPreset.For(settings.Kind).Address!, $"{settings.Account}/ai/v1/");
        }

        var address = settings.HasOwnAddress ? settings.Address! : ModelProviderPreset.For(settings.Kind).Address!;
        return address.AbsolutePath.EndsWith('/', StringComparison.Ordinal) ? address : new Uri(address.AbsoluteUri + "/");
    }
}
