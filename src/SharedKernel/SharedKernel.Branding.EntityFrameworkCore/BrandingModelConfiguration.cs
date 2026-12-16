using System.Globalization;
using Microsoft.EntityFrameworkCore;
using SharedKernel.EntityFrameworkCore;

namespace SharedKernel.Branding.EntityFrameworkCore;

/// <summary>Adds the Branding source model to a context that takes <see cref="IDbContextConfiguration{TContext}" /> parts.</summary>
/// <typeparam name="TContext">The context type.</typeparam>
internal sealed class BrandingModelConfiguration<TContext>(BrandingStoreOptions options) : IDbContextConfiguration<TContext>
    where TContext : DbContext
{
    private const int MaxContentTypeLength = 32;
    private const int MaxKindLength = 32;
    private const int MaxTextLength = 256;

    /// <inheritdoc />
    public void ConfigureModel(ModelBuilder modelBuilder)
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);

        var schema = options.Schema;
        modelBuilder.Entity<BrandingLogoRecord>(entity =>
        {
            entity.ToTable(options.LogosTable, schema, table => table.HasCheckConstraint(
                $"CK_{options.LogosTable}_ContentLength",
                string.Create(CultureInfo.InvariantCulture, $"""octet_length("Content") BETWEEN 1 AND {BrandingLogoLimits.MaxEncodedBytes}""")));
            entity.HasKey(logo => logo.Sha256);
            entity.Property(logo => logo.Sha256).HasMaxLength(BrandingLogoPath.HashLength).IsFixedLength().ValueGeneratedNever();
            entity.Property(logo => logo.ContentType).HasMaxLength(MaxContentTypeLength).IsRequired();
            entity.Property(logo => logo.Content).IsRequired();
            entity.Property(logo => logo.StoredAt).IsRequired();
        });

        modelBuilder.Entity<BrandingSettingsRecord>(entity =>
        {
            entity.ToTable(options.SettingsTable, schema);
            entity.HasKey(settings => settings.Id);
            entity.Property(settings => settings.Id).ValueGeneratedNever();
            entity.Property(settings => settings.BrandName).HasMaxLength(BrandingContractConstants.MaxBrandNameLength).IsRequired();
            entity.Property(settings => settings.PrimaryColor).HasMaxLength(BrandingContractConstants.MaxCssColorLength).IsRequired();
            entity.Property(settings => settings.AccentColor).HasMaxLength(BrandingContractConstants.MaxCssColorLength).IsRequired();
            entity.Property(settings => settings.BackgroundColor).HasMaxLength(BrandingContractConstants.MaxCssColorLength).IsRequired();
            entity.Property(settings => settings.TextColor).HasMaxLength(BrandingContractConstants.MaxCssColorLength).IsRequired();
            entity.Property(settings => settings.HeadingFontFamily).HasMaxLength(BrandingContractConstants.MaxFontFamilyLength).IsRequired();
            entity.Property(settings => settings.BodyFontFamily).HasMaxLength(BrandingContractConstants.MaxFontFamilyLength).IsRequired();
            entity.Property(settings => settings.LogoUri).HasMaxLength(BrandingContractConstants.MaxLogoUriLength);
            entity.Property(settings => settings.LogoSha256).HasMaxLength(BrandingLogoPath.HashLength).IsFixedLength();
            entity.HasOne<BrandingLogoRecord>().WithMany().HasForeignKey(settings => settings.LogoSha256).OnDelete(DeleteBehavior.Restrict);
            entity.Property(settings => settings.SourceEpoch).IsRequired();
            entity.Property(settings => settings.SourceRevision).IsRequired().IsConcurrencyToken();
        });

        modelBuilder.Entity<BrandingSettingsRevisionRecord>(entity =>
        {
            entity.ToTable(options.RevisionsTable, schema);
            entity.HasKey(revision => revision.Id);
            entity.Property(revision => revision.Id).ValueGeneratedNever();
            entity.HasIndex(revision => new { revision.SourceEpoch, revision.SourceRevision }).HasUniqueRule(BrandingSettingsRevisionRecord.UniqueRule);
            entity.Property(revision => revision.BrandName).HasMaxLength(BrandingContractConstants.MaxBrandNameLength).IsRequired();
            entity.Property(revision => revision.PrimaryColor).HasMaxLength(BrandingContractConstants.MaxCssColorLength).IsRequired();
            entity.Property(revision => revision.AccentColor).HasMaxLength(BrandingContractConstants.MaxCssColorLength).IsRequired();
            entity.Property(revision => revision.BackgroundColor).HasMaxLength(BrandingContractConstants.MaxCssColorLength).IsRequired();
            entity.Property(revision => revision.TextColor).HasMaxLength(BrandingContractConstants.MaxCssColorLength).IsRequired();
            entity.Property(revision => revision.HeadingFontFamily).HasMaxLength(BrandingContractConstants.MaxFontFamilyLength).IsRequired();
            entity.Property(revision => revision.BodyFontFamily).HasMaxLength(BrandingContractConstants.MaxFontFamilyLength).IsRequired();
            entity.Property(revision => revision.LogoUri).HasMaxLength(BrandingContractConstants.MaxLogoUriLength);
            entity.Property(revision => revision.LogoSha256).HasMaxLength(BrandingLogoPath.HashLength).IsFixedLength();
            entity.HasOne<BrandingLogoRecord>().WithMany().HasForeignKey(revision => revision.LogoSha256).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<BrandingRecoveryAuditRecord>(entity =>
        {
            entity.ToTable(options.RecoveryAuditsTable, schema);
            entity.HasKey(audit => audit.Id);
            entity.Property(audit => audit.Id).ValueGeneratedNever();
            entity.Property(audit => audit.Kind).HasMaxLength(MaxKindLength).IsRequired();
            entity.Property(audit => audit.Reason).HasMaxLength(MaxTextLength).IsRequired();
            entity.Property(audit => audit.IncidentReference).HasMaxLength(MaxTextLength).IsRequired();
            entity.Property(audit => audit.Actor).HasMaxLength(MaxTextLength).IsRequired();
        });
    }
}
