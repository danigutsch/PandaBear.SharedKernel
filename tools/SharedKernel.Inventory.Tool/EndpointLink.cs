namespace SharedKernel.Inventory.Tool;

/// <summary>One link that a person is handed.</summary>
/// <param name="Label">What the link is, for the verdict.</param>
/// <param name="Url">The absolute HTTP or HTTPS URL.</param>
/// <param name="Status">The status that the first answer must have, or <see langword="null"/> when none is declared.</param>
/// <param name="RedirectTo">The absolute URL that the first answer must redirect to, or <see langword="null"/> when none is declared.</param>
/// <param name="Marker">Text that the first answer's body must contain, or <see langword="null"/> when none is declared.</param>
internal sealed record EndpointLink(string Label, Uri Url, int? Status, Uri? RedirectTo, string? Marker);
