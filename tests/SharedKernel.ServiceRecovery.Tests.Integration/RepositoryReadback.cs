namespace SharedKernel.ServiceRecovery.Tests.Integration;

/// <summary>The blob that an authenticated read of a site's repository returned, next to the blob that was seeded.</summary>
/// <param name="Blob">The blob read from the site.</param>
/// <param name="Seeded">The blob that was written before the recovery.</param>
internal sealed record RepositoryReadback(string Blob, string Seeded);
