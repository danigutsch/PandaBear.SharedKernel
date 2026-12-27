namespace SharedKernel.Android;

/// <summary>One QR code of a list.</summary>
/// <param name="Name">The name in its file name.</param>
/// <param name="Url">The address in the code.</param>
internal sealed record QrCodeListEntry(string Name, string Url);
