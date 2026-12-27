namespace SharedKernel.AI;

/// <summary>Image reference carried by an image content part.</summary>
/// <param name="Url">HTTP or data URL the model reads the image from.</param>
internal sealed record LiteLlmImageUrl(string Url);
