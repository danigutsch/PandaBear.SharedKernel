using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using Microsoft.Extensions.AI;

namespace SharedKernel.AI.Models;

/// <summary>
/// Sends each request to the first chosen model that follows the rules and can take it. When a limit is reached it goes on with the next one.
/// It never relaxes the rules. Keep one router for the whole application, because it remembers which models have to rest.
/// </summary>
/// <param name="source">Gives the rules and the chosen models.</param>
/// <param name="clock">Tells when a model can be tried again.</param>
public sealed class ModelRouter(IModelSource source, TimeProvider clock) : IChatClient
{
    /// <summary>The key in <see cref="ChatResponse.AdditionalProperties"/> that holds the <see cref="ModelProviderSettings.Id"/> of the provider that answered.</summary>
    public const string ProviderProperty = "provider";

    private static readonly TimeSpan ShortRest = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan LongRest = TimeSpan.FromHours(1);

    private readonly ConcurrentDictionary<(object Provider, string? Model), Rest> _rests = new();
    private readonly ConcurrentDictionary<object, bool> _charged = new();

    /// <inheritdoc />
    /// <exception cref="ArgumentNullException"><paramref name="messages"/> is <see langword="null"/>.</exception>
    /// <exception cref="NoModelAvailableException">No chosen model can take the request.</exception>
    /// <exception cref="ModelRequestException">The provider refuses the request itself, so another model would not help.</exception>
    /// <exception cref="NotSupportedException">The conversation or the options hold something that the format cannot carry.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
    public async Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(messages);

        IReadOnlyList<ChatMessage> conversation = [.. messages];
        var setup = await source.Read(cancellationToken).ConfigureAwait(false);
        var rejections = new List<ModelRejection>(setup.Rejections);
        foreach (var candidate in setup.Candidates)
        {
            if (Rejection(candidate, setup.Mode, options) is { } rejection)
            {
                rejections.Add(rejection);
                continue;
            }

            try
            {
                var answer = await candidate.Provider.Ask(candidate.Model, setup.Mode, conversation, options, cancellationToken).ConfigureAwait(false);
                if (setup.Mode.FreeOnly && answer.AdditionalProperties?.GetValueOrDefault(ModelProvider.CostProperty) is decimal and > 0)
                {
                    await Stop(candidate).ConfigureAwait(false);
                }

                (answer.AdditionalProperties ??= [])[ProviderProperty] = candidate.Provider.Settings.Id;
                return answer;
            }
            catch (ModelRequestException failure) when (failure.Problem is not ModelProblem.RequestRefused)
            {
                rejections.Add(setup.Mode.FreeOnly && failure.Cost > 0
                    ? await Stop(candidate).ConfigureAwait(false)
                    : await LetRest(candidate, failure, cancellationToken).ConfigureAwait(false));
            }
        }

        throw new NoModelAvailableException(rejections);
    }

    /// <inheritdoc />
    /// <remarks>The whole answer arrives at once; the providers are not asked to stream.</remarks>
    public async IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(
        IEnumerable<ChatMessage> messages, ChatOptions? options = null, [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        var answer = await GetResponseAsync(messages, options, cancellationToken).ConfigureAwait(false);
        foreach (var update in answer.ToChatResponseUpdates())
        {
            yield return update;
        }
    }

    /// <inheritdoc />
    /// <exception cref="ArgumentNullException"><paramref name="serviceType"/> is <see langword="null"/>.</exception>
    public object? GetService(Type serviceType, object? serviceKey = null)
    {
        ArgumentNullException.ThrowIfNull(serviceType);

        return serviceKey is null && serviceType.IsInstanceOfType(this) ? this : null;
    }

    /// <inheritdoc />
    public void Dispose()
    {
        // WHY: The providers and their client belong to the source.
    }

    private static TimeSpan RestAfter(ModelProblem problem)
        => problem is ModelProblem.RateLimited or ModelProblem.Unavailable or ModelProblem.InvalidAnswer ? ShortRest : LongRest;

    private static ModelRejection Rejected(ModelCandidate candidate, ModelProblem problem, DateTimeOffset? retryAt, bool concernsProvider = false)
        => new(candidate.Provider.Settings.Id, candidate.Model.Id, problem, retryAt) { ConcernsProvider = concernsProvider };

    private ModelRejection? Rejection(ModelCandidate candidate, ModelMode mode, ChatOptions? options)
    {
        if (candidate.Provider.ProblemWith(candidate.Model, mode) is { } problem)
        {
            return Rejected(candidate, problem, null);
        }

        if (options?.Tools is { Count: > 0 } && !candidate.Model.CallsTools)
        {
            return Rejected(candidate, ModelProblem.NoToolCalls, null);
        }

        if (mode.FreeOnly && _charged.ContainsKey(candidate.Provider.Settings.Identity))
        {
            return Rejected(candidate, ModelProblem.Charged, null, concernsProvider: true);
        }

        return RejectionByRest(candidate, isForProvider: true) ?? RejectionByRest(candidate, isForProvider: false);
    }

    private ModelRejection? RejectionByRest(ModelCandidate candidate, bool isForProvider)
        => _rests.TryGetValue(RestKey(candidate, isForProvider), out var rest) && rest.Until > clock.GetUtcNow()
            ? Rejected(candidate, rest.Problem, rest.Until, isForProvider)
            : null;

    private async Task<ModelRejection> LetRest(ModelCandidate candidate, ModelRequestException failure, CancellationToken ct)
    {
        var rest = new Rest(failure.Problem, failure.RetryAt ?? clock.GetUtcNow() + RestAfter(failure.Problem));

        // WHY: Another request can have hit a longer limit in the meantime.
        _rests.AddOrUpdate(RestKey(candidate, failure.ConcernsProvider), rest, (_, known) => known.Until > rest.Until ? known : rest);
        var rejection = Rejected(candidate, rest.Problem, rest.Until, failure.ConcernsProvider);
        await source.Report(rejection, ct).ConfigureAwait(false);
        return rejection;
    }

    private async Task<ModelRejection> Stop(ModelCandidate candidate)
    {
        _charged[candidate.Provider.Settings.Identity] = true;
        var rejection = Rejected(candidate, ModelProblem.Charged, null, concernsProvider: true);

        // WHY: The source has to remember this even when the caller gives up now.
        await source.Report(rejection, CancellationToken.None).ConfigureAwait(false);
        return rejection;
    }

    // A rest for every model of a provider has no model in its key. The settings are part of it, so a provider with a new key is tried at once.
    private static (object Provider, string? Model) RestKey(ModelCandidate candidate, bool isForProvider)
        => (candidate.Provider.Settings.Identity, isForProvider ? null : candidate.Model.Id);

    /// <summary>Why a model is left alone.</summary>
    /// <param name="Problem">The reason.</param>
    /// <param name="Until">When it can be tried again.</param>
    private sealed record Rest(ModelProblem Problem, DateTimeOffset Until);
}
