namespace SharedKernel.AI.Models;

/// <summary>Why the router did not use a model.</summary>
/// <param name="ProviderId">The <see cref="ModelProviderSettings.Id"/> of the provider.</param>
/// <param name="ModelId">The model.</param>
/// <param name="Problem">The reason.</param>
/// <param name="RetryAt">When the router tries the model again, or <see langword="null"/> when that takes a change in the rules or the settings.</param>
public sealed record ModelRejection(string ProviderId, string ModelId, ModelProblem Problem, DateTimeOffset? RetryAt)
{
    /// <summary>Gets a value indicating whether no other model of the provider can be used either, such as after a limit on the account.</summary>
    public bool ConcernsProvider { get; init; }
}
