namespace SharedKernel.Inventory.Tool;

/// <summary>One word of a flags column and the condition under which an entry carries it.</summary>
/// <param name="Text">The word, in which <c>{field}</c> stands for the text of a field of the entry.</param>
/// <param name="When">The condition.</param>
internal sealed record SecretsDocFlag(string Text, SecretsDocCondition When);
