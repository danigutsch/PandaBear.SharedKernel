namespace SharedKernel.Android;

/// <summary>The JSON shape of a list of QR codes.</summary>
/// <param name="Version">Format version; only <c>1</c> is supported.</param>
/// <param name="Codes">The codes.</param>
internal sealed record QrCodeListDocument(int Version, IReadOnlyList<QrCodeListEntry> Codes);
