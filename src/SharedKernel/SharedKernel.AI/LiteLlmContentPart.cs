using System.Text.Json.Serialization;

namespace SharedKernel.AI;

/// <summary>One text or image part of a chat message.</summary>
/// <param name="Type">Part kind discriminator, such as text or image_url.</param>
/// <param name="Text">Text payload, set only for text parts.</param>
/// <param name="ImageUrl">Image reference, set only for image parts.</param>
internal sealed record LiteLlmContentPart(
    string Type,
    string? Text,
    [property: JsonPropertyName("image_url")] LiteLlmImageUrl? ImageUrl);
