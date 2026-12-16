namespace SharedKernel.Branding.AspNetCore.Tests.Unit;

/// <summary>An in-memory revision store with the semantics the endpoints rely on.</summary>
internal sealed class InMemoryBrandingStore : IBrandingSettingsStore, IBrandingSettingsRevisionStore
{
    /// <summary>Epoch fixture value.</summary>
    public static readonly Guid Epoch = Guid.Parse("11111111-1111-7111-8111-111111111111");

    private readonly Dictionary<string, BrandingLogo> logos = [];

    /// <summary>Gets the current the tests observe.</summary>
    public BrandingSettingsSnapshot? Current { get; set; }

    /// <summary>Gets or sets whether a save or a logo replacement loses the race to another writer.</summary>
    public bool ThrowConflictOnSave { get; set; }

    /// <summary>Get settings for the tests.</summary>
    public Task<BrandingSettings?> GetSettings(CancellationToken ct) => Task.FromResult(Current?.Settings);

    /// <summary>Save settings for the tests.</summary>
    public Task SaveSettings(BrandingSettings settings, CancellationToken ct) => throw new NotSupportedException();

    /// <summary>Get current for the tests.</summary>
    public Task<BrandingSettingsSnapshot?> GetCurrent(CancellationToken ct) => Task.FromResult(Current);

    /// <summary>Save if match for the tests.</summary>
    public Task<BrandingSettingsSnapshot?> SaveIfMatch(
        BrandingSettings settings,
        Func<BrandingSettingsSnapshot?, bool> precondition,
        CancellationToken ct)
    {
        if (ThrowConflictOnSave)
        {
            throw new BrandingRevisionConflictException();
        }

        if (!precondition(Current))
        {
            return Task.FromResult<BrandingSettingsSnapshot?>(null);
        }

        Current = new BrandingSettingsSnapshot(settings, Epoch, (Current?.SourceRevision ?? 0) + 1);
        return Task.FromResult<BrandingSettingsSnapshot?>(Current);
    }

    /// <summary>Replace logo if match for the tests.</summary>
    public Task<BrandingSettingsSnapshot?> ReplaceLogoIfMatch(
        BrandingLogo? logo,
        Func<BrandingSettingsSnapshot?, bool> precondition,
        CancellationToken ct)
    {
        if (ThrowConflictOnSave)
        {
            throw new BrandingRevisionConflictException();
        }

        if (!precondition(Current))
        {
            return Task.FromResult<BrandingSettingsSnapshot?>(null);
        }

        var dto = Current!.Settings.ToDto();
        dto.LogoUri = logo is null ? null : BrandingLogoPath.For(logo.Sha256);
        if (logo is not null)
        {
            logos[logo.Sha256] = logo;
        }

        var settings = BrandingSettings.Create(dto, BrandingTestHost.Fonts).Value;
        Current = new BrandingSettingsSnapshot(settings, Epoch, Current.SourceRevision + 1);
        return Task.FromResult<BrandingSettingsSnapshot?>(Current);
    }

    /// <summary>Get logo for the tests.</summary>
    public Task<BrandingLogo?> GetLogo(string sha256, CancellationToken ct) =>
        Task.FromResult(logos.GetValueOrDefault(sha256));
}
