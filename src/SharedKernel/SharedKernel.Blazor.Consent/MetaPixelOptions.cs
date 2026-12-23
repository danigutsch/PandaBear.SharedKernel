namespace SharedKernel.Blazor.Consent;

/// <summary>The settings of the <see cref="MetaPixel" /> component. Without a <see cref="PixelId" /> the component renders nothing.</summary>
public sealed class MetaPixelOptions
{
    /// <summary>Gets or sets the pixel id, 5 to 20 digits, or <see langword="null" /> or blank for none.</summary>
    public string? PixelId { get; set; }

    /// <summary>Gets a value indicating whether an id is set.</summary>
    internal bool IsActive => !string.IsNullOrWhiteSpace(PixelId);

    /// <summary>Checks the settings.</summary>
    /// <returns>What is wrong, without the value, or <see langword="null" />.</returns>
    internal string? Problem() => IsActive && !TagValue.IsPixelId(PixelId) ? "PixelId is not a pixel id of 5 to 20 digits." : null;
}
