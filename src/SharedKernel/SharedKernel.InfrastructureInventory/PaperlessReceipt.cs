namespace SharedKernel.InfrastructureInventory;

/// <summary>Describes one protected original retained independently of the application's database.</summary>
/// <param name="TokenSecret">Encrypted selector for an operator's document-read credential.</param>
/// <param name="DocumentId">Expected document primary key.</param>
/// <param name="OriginalBytes">Exact size of the original file.</param>
/// <param name="OriginalSha256">Expected SHA-256 of the actual original bytes.</param>
public sealed record PaperlessReceipt(string TokenSecret, int DocumentId, int OriginalBytes, string OriginalSha256);
