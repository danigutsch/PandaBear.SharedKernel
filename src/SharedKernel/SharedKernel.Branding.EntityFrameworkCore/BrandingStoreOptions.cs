using SharedKernel.PostgreSql;

namespace SharedKernel.Branding.EntityFrameworkCore;

/// <summary>
/// Configures the revisioned Branding source store: the database objects it maps, the settings it starts from and how it
/// reclaims logos that no revision references. The defaults map the objects the first adopter already runs, so moving to this
/// package needs no schema change.
/// </summary>
public sealed class BrandingStoreOptions
{
    /// <summary>The default schema of the Branding tables.</summary>
    public const string DefaultSchema = "branding";

    /// <summary>Gets or sets the schema that holds the Branding tables; it must be an unquoted PostgreSQL identifier.</summary>
    public string Schema { get; set; } = DefaultSchema;

    /// <summary>Gets or sets the table of the current settings row.</summary>
    public string SettingsTable { get; set; } = "BrandingSettings";

    /// <summary>Gets or sets the table of the immutable settings revisions.</summary>
    public string RevisionsTable { get; set; } = "BrandingSettingsRevisions";

    /// <summary>Gets or sets the table of the content-addressed logos.</summary>
    public string LogosTable { get; set; } = "BrandingLogos";

    /// <summary>Gets or sets the table of the source recovery audit.</summary>
    public string RecoveryAuditsTable { get; set; } = "BrandingRecoveryAudits";

    /// <summary>Gets or sets the font families settings may use; each value is the canonical casing.</summary>
    public required IReadOnlyCollection<string> AllowedFontFamilies { get; set; }

    /// <summary>Gets or sets the settings the store starts at revision 1 when no row exists yet.</summary>
    public required BrandingSettingsDto DefaultSettings { get; set; }

    /// <summary>Gets or sets how old an unreferenced logo must be before reclamation deletes it.</summary>
    public TimeSpan OrphanGracePeriod { get; set; } = TimeSpan.FromDays(1);

    /// <summary>Gets or sets the most logos one reclamation batch deletes.</summary>
    public int ReclamationBatchSize { get; set; } = 128;

    /// <summary>Gets or sets the delay between reclamation batches.</summary>
    public TimeSpan ReclamationInterval { get; set; } = TimeSpan.FromHours(1);

    /// <summary>Rejects options the store cannot work with.</summary>
    /// <exception cref="ArgumentException">An identifier or the default settings are invalid.</exception>
    /// <exception cref="ArgumentNullException">A required value is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A limit is zero or negative.</exception>
    internal void Validate()
    {
        foreach (var identifier in new[] { Schema, SettingsTable, RevisionsTable, LogosTable, RecoveryAuditsTable })
        {
            if (!PostgreSqlIdentifier.IsUnquoted(identifier))
            {
                throw new ArgumentException($"'{identifier}' is not a PostgreSQL identifier the Branding store can write into SQL.", nameof(BrandingStoreOptions));
            }
        }

        ArgumentNullException.ThrowIfNull(AllowedFontFamilies);
        ArgumentNullException.ThrowIfNull(DefaultSettings);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(OrphanGracePeriod, TimeSpan.Zero, nameof(OrphanGracePeriod));
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(ReclamationBatchSize, nameof(ReclamationBatchSize));
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(ReclamationInterval, TimeSpan.Zero, nameof(ReclamationInterval));

        if (BrandingSettings.Create(DefaultSettings, AllowedFontFamilies).IsFailure)
        {
            throw new ArgumentException("The default Branding settings are not valid for the allowed font families.", nameof(BrandingStoreOptions));
        }
    }
}
