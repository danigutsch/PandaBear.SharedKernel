using Microsoft.EntityFrameworkCore;
using SharedKernel.PostgreSql;

namespace SharedKernel.Branding.EntityFrameworkCore.Projection;

/// <summary>
/// Configures the consumer-side Branding projection store: where its tables live and how it commits. The defaults map the
/// objects the first adopter already runs.
/// </summary>
public sealed class BrandingProjectionStorageOptions
{
    /// <summary>The default schema of the projection tables.</summary>
    public const string DefaultSchema = "branding_projection";

    /// <summary>Gets or sets the schema that holds the projection tables; it must be an unquoted PostgreSQL identifier.</summary>
    public string Schema { get; set; } = DefaultSchema;

    /// <summary>Gets or sets the unique rule that names a lost race on the projection, inbox and recovery keys.</summary>
    public required string LostRaceRule { get; set; }

    /// <summary>
    /// Gets or sets how the store commits staged changes. The host supplies the save that translates its lost races and unique
    /// rules, because a plain save reports a lost race as a database error.
    /// </summary>
    public required Func<DbContext, CancellationToken, Task> SaveChanges { get; set; }

    /// <summary>Rejects options the projection store cannot work with.</summary>
    /// <exception cref="ArgumentException">The schema or the lost-race rule is invalid.</exception>
    /// <exception cref="ArgumentNullException">The save delegate is <see langword="null"/>.</exception>
    internal void Validate()
    {
        if (!PostgreSqlIdentifier.IsUnquoted(Schema))
        {
            throw new ArgumentException($"'{Schema}' is not a PostgreSQL identifier the projection store can map.", nameof(BrandingProjectionStorageOptions));
        }

        ArgumentException.ThrowIfNullOrWhiteSpace(LostRaceRule);
        ArgumentNullException.ThrowIfNull(SaveChanges);
    }
}
