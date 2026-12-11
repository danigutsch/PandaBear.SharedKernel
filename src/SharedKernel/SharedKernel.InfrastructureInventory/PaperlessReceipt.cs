namespace SharedKernel.InfrastructureInventory;

/// <summary>Describes one protected original retained independently of the application's database.</summary>
/// <param name="TokenSecret">Encrypted selector for an operator's document-read credential.</param>
/// <param name="DocumentId">Expected document primary key.</param>
/// <param name="OriginalBytes">Exact size of the original file.</param>
/// <param name="OriginalSha256">Expected SHA-256 of the actual original bytes.</param>
public sealed record PaperlessReceipt(string TokenSecret, int DocumentId, int OriginalBytes, string OriginalSha256)
{
    /// <summary>Gets the username of the ordinary account that owns the document-read token, or <see langword="null"/> when the site has not declared it; the document readback refuses to run without it.</summary>
    public string? Username { get; init; }
}
