using Microsoft.EntityFrameworkCore;
using SharedKernel.EntityFrameworkCore;

namespace SharedKernel.Branding.EntityFrameworkCore.Projection;

/// <summary>Adds the Branding projection model to a context that takes <see cref="IDbContextConfiguration{TContext}" /> parts.</summary>
/// <typeparam name="TContext">The context type.</typeparam>
internal sealed class BrandingProjectionModelConfiguration<TContext>(BrandingProjectionStorageOptions options) : IDbContextConfiguration<TContext>
    where TContext : DbContext
{
    private const int MaxNameLength = BrandingContractConstants.MaxBrandNameLength;
    private const int MaxColorLength = BrandingContractConstants.MaxCssColorLength;
    private const int MaxLogoUriLength = BrandingContractConstants.MaxLogoUriLength;
    private const int Sha256HexLength = BrandingLogoPath.HashLength;
    private const int MaxContentTypeLength = 64;
    private const int MaxReasonCodeLength = 64;
    private const int MaxOutcomeLength = 16;
    private const int MaxStatusLength = 16;
    private const int MaxKindLength = 32;
    private const int MaxTextLength = 256;

    /// <inheritdoc />
    public void ConfigureModel(ModelBuilder modelBuilder)
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);

        var schema = options.Schema;
        modelBuilder.Entity<BrandingProjectionRecord>(entity =>
        {
            entity.ToTable("settings", schema);
            entity.HasKey(projection => projection.Id).HasUniqueRule(options.LostRaceRule);
            entity.Property(projection => projection.Id).ValueGeneratedNever();
            entity.Property(projection => projection.SourceEpoch).IsRequired();
            entity.Property(projection => projection.SourceRevision).IsRequired().IsConcurrencyToken();
            entity.Property(projection => projection.BrandName).HasMaxLength(MaxNameLength).IsRequired();
            entity.Property(projection => projection.PrimaryColor).HasMaxLength(MaxColorLength).IsRequired();
            entity.Property(projection => projection.AccentColor).HasMaxLength(MaxColorLength).IsRequired();
            entity.Property(projection => projection.BackgroundColor).HasMaxLength(MaxColorLength).IsRequired();
            entity.Property(projection => projection.TextColor).HasMaxLength(MaxColorLength).IsRequired();
            entity.Property(projection => projection.HeadingFontFamily).HasMaxLength(MaxNameLength).IsRequired();
            entity.Property(projection => projection.BodyFontFamily).HasMaxLength(MaxNameLength).IsRequired();
            entity.Property(projection => projection.LogoUri).HasMaxLength(MaxLogoUriLength);
            entity.Property(projection => projection.LogoSha256).HasColumnName("LogoSha256").HasMaxLength(Sha256HexLength);
            entity.Property(projection => projection.LogoContentType).HasColumnName("LogoContentType").HasMaxLength(MaxContentTypeLength);
            entity.Property(projection => projection.LogoContent).HasColumnName("LogoContent").HasColumnType("bytea");
        });

        modelBuilder.Entity<BrandingInboxRecord>(entity =>
        {
            entity.ToTable("inbox_messages", schema);
            entity.HasKey(message => message.EventId).HasUniqueRule(options.LostRaceRule);
            entity.Property(message => message.EventId).ValueGeneratedNever();
            entity.Property(message => message.Outcome).HasConversion<string>().HasMaxLength(MaxOutcomeLength).IsRequired();
            entity.Property(message => message.ReasonCode).HasMaxLength(MaxReasonCodeLength);
            entity.HasIndex(message => message.Outcome);
        });

        modelBuilder.Entity<BrandingRecoveryRecord>(entity =>
        {
            entity.ToTable("recovery", schema);
            entity.HasKey(recovery => recovery.Id).HasUniqueRule(options.LostRaceRule);
            entity.Property(recovery => recovery.Id).ValueGeneratedNever();
            entity.Property(recovery => recovery.Version).IsRecordVersion();
            entity.Property(recovery => recovery.Status).HasConversion<string>().HasMaxLength(MaxStatusLength).IsRequired();
            entity.Property(recovery => recovery.Reason).HasMaxLength(MaxTextLength);
            entity.Property(recovery => recovery.AuthorizationReason).HasMaxLength(MaxTextLength);
            entity.Property(recovery => recovery.IncidentReference).HasMaxLength(MaxTextLength);
            entity.Property(recovery => recovery.AuthorizedBy).HasMaxLength(MaxTextLength);
        });

        modelBuilder.Entity<ProjectionRecoveryAuditRecord>(entity =>
        {
            entity.ToTable("recovery_audit", schema);
            entity.HasKey(audit => audit.Id);
            entity.Property(audit => audit.Id).ValueGeneratedNever();
            entity.Property(audit => audit.Kind).HasConversion<string>().HasMaxLength(MaxKindLength).IsRequired();
            entity.Property(audit => audit.Reason).HasMaxLength(MaxTextLength).IsRequired();
            entity.Property(audit => audit.IncidentReference).HasMaxLength(MaxTextLength).IsRequired();
            entity.Property(audit => audit.Actor).HasMaxLength(MaxTextLength).IsRequired();
            entity.HasIndex(audit => new { audit.Kind, audit.OldEpoch });
        });
    }
}
