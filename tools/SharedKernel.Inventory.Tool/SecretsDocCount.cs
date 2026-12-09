namespace SharedKernel.Inventory.Tool;

/// <summary>One figure of a table heading: how many entries meet a condition.</summary>
/// <param name="Label">What the figure counts.</param>
/// <param name="When">The condition.</param>
internal sealed record SecretsDocCount(string Label, SecretsDocCondition When);
