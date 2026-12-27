namespace SharedKernel.AI;

/// <summary>Alt text and caption the model generated for an image.</summary>
/// <param name="AltText">Short description of the image for assistive technology.</param>
/// <param name="Caption">Optional visible caption, or null when none applies.</param>
internal sealed record GeneratedImageText(string AltText, string? Caption);
