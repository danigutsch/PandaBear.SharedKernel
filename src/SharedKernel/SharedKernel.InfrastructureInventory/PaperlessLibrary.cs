namespace SharedKernel.InfrastructureInventory;

/// <summary>Identifies the library mount and the independently held evidence needed to recover its contents.</summary>
/// <param name="Root">Absolute host directory containing media, consume and export.</param>
/// <param name="MarkerSha256">SHA-256 of the site-provisioned .paperless-library file on that filesystem.</param>
/// <param name="ExportPassphraseSecret">Encrypted selector for native document export and import operations.</param>
/// <param name="Readback">Independently retained receipt for one original document.</param>
public sealed record PaperlessLibrary(string Root, string MarkerSha256, string ExportPassphraseSecret, PaperlessReceipt Readback);
