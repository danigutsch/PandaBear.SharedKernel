namespace SharedKernel.AI;

/// <summary>Single chat message made of one or more content parts.</summary>
/// <param name="Role">Author role of the message, such as system or user.</param>
/// <param name="Content">Text and image parts that carry the message payload.</param>
internal sealed record LiteLlmMessage(string Role, IReadOnlyList<LiteLlmContentPart> Content);
