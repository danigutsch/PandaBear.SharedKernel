namespace SharedKernel.AI.Models;

/// <summary>What the router can use at this moment.</summary>
/// <param name="Mode">The rules.</param>
/// <param name="Candidates">The chosen models, the preferred one first.</param>
public sealed record ModelSetup(ModelMode Mode, IReadOnlyList<ModelCandidate> Candidates)
{
    /// <summary>
    /// Gets the chosen models that the source itself keeps from being used, for example because their provider could not be asked whether they are
    /// still free. They are not tried, but their reasons are part of <see cref="NoModelAvailableException"/>.
    /// </summary>
    public IReadOnlyList<ModelRejection> Rejections { get; init; } = [];
}
