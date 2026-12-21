using Microsoft.EntityFrameworkCore;

namespace SharedKernel.Branding.EntityFrameworkCore;

/// <summary>Coordinates immutable logo insertion and orphan reclamation on PostgreSQL.</summary>
internal sealed class BrandingLogoSql
{
    private const string InsertTemplate = """
        INSERT INTO @logos ("Sha256", "ContentType", "Content", "StoredAt")
        VALUES ({0}, {1}, {2}, {3})
        ON CONFLICT ("Sha256") DO NOTHING
        """;

    private const string LockTemplate = """
        SELECT true AS "Value"
        FROM @logos
        WHERE "Sha256" = {0}
        FOR KEY SHARE
        """;

    private const string DeleteOrphansTemplate = """
        WITH candidates AS (
            SELECT logo."Sha256"
            FROM @logos AS logo
            WHERE logo."StoredAt" < {0}
              AND NOT EXISTS (
                  SELECT 1 FROM @settings current_settings
                  WHERE current_settings."LogoSha256" = logo."Sha256")
              AND NOT EXISTS (
                  SELECT 1 FROM @revisions revision
                  WHERE revision."LogoSha256" = logo."Sha256")
            ORDER BY logo."StoredAt", logo."Sha256"
            LIMIT {1}
            FOR UPDATE OF logo SKIP LOCKED
        )
        DELETE FROM @logos AS logo
        USING candidates
        WHERE logo."Sha256" = candidates."Sha256"
        """;

    private readonly string insert;
    private readonly string keyLock;
    private readonly string deleteOrphans;

    /// <summary>Builds the statements for the configured, already validated identifiers.</summary>
    /// <exception cref="ArgumentNullException"><paramref name="options"/> is <see langword="null"/>.</exception>
    public BrandingLogoSql(BrandingStoreOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        insert = Bind(InsertTemplate, options);
        keyLock = Bind(LockTemplate, options);
        deleteOrphans = Bind(DeleteOrphansTemplate, options);
    }

    /// <summary>Inserts or reuses a logo and locks it until the transaction commits its references.</summary>
    public async Task InsertOrReuse(DbContext context, BrandingLogo logo, DateTimeOffset storedAt, CancellationToken ct)
    {
        var parameters = new object[] { logo.Sha256, logo.ContentType, logo.Content.ToArray(), storedAt };
        do
        {
            await context.Database.ExecuteSqlRawAsync(insert, parameters, ct).ConfigureAwait(false);
            // WHY: A collector can delete an old orphan between a conflict and the key lock. Retry with a fresh insert.
        }
        while (!await context.Database.SqlQueryRaw<bool>(keyLock, logo.Sha256).SingleOrDefaultAsync(ct).ConfigureAwait(false));
    }

    /// <summary>Deletes one batch of old logos that are referenced by neither current settings nor revision history.</summary>
    public async Task<int> Reclaim(DbContext context, DateTimeOffset cutoff, int batchSize, CancellationToken ct) =>
        await context.Database.ExecuteSqlRawAsync(deleteOrphans, [cutoff, batchSize], ct).ConfigureAwait(false);

    private static string Bind(string template, BrandingStoreOptions options) => template
        .Replace("@logos", Qualified(options, options.LogosTable), StringComparison.Ordinal)
        .Replace("@settings", Qualified(options, options.SettingsTable), StringComparison.Ordinal)
        .Replace("@revisions", Qualified(options, options.RevisionsTable), StringComparison.Ordinal);

    private static string Qualified(BrandingStoreOptions options, string table) => $"\"{options.Schema}\".\"{table}\"";
}
