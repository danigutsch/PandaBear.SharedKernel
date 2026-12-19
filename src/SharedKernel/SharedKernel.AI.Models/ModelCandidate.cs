namespace SharedKernel.AI.Models;

/// <summary>A model that was chosen for use.</summary>
/// <param name="Provider">Who offers it.</param>
/// <param name="Model">The model.</param>
public sealed record ModelCandidate(ModelProvider Provider, ModelOffer Model);
