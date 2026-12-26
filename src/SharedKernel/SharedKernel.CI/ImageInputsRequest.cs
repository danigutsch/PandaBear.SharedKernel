namespace SharedKernel.CI;

/// <summary>Names the archive of a job image's inputs to fetch and where its files go.</summary>
/// <param name="Address">The absolute HTTPS address of the archive.</param>
/// <param name="Sha256">The lowercase SHA-256 of the archive.</param>
/// <param name="Checksums">The <c>SHA256SUMS</c> file of the recipe, which lists every input.</param>
/// <param name="Output">The directory to create for the inputs; it must not exist.</param>
/// <param name="MaxBytes">The largest accepted archive.</param>
public sealed record ImageInputsRequest(Uri Address, string Sha256, string Checksums, string Output, long MaxBytes);
