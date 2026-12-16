using SharedKernel.Branding;

namespace SharedKernel.Blazor.Site.Tests.Theming;

/// <summary>Builds the Branding settings that the Branding theme tests share.</summary>
internal static class BrandingSettingsFixtures
{
    /// <summary>Creates valid settings, with the given values replacing the defaults.</summary>
    public static BrandingSettingsDto Create(
        string primary = "#1F4E79",
        string accent = "#8A3A00",
        string background = "#FFFFFF",
        string text = "#1A1A1A",
        string headingFont = "Georgia",
        string bodyFont = "Inter") => new()
        {
            BrandName = "Brand",
            PrimaryColor = primary,
            AccentColor = accent,
            BackgroundColor = background,
            TextColor = text,
            HeadingFontFamily = headingFont,
            BodyFontFamily = bodyFont
        };
}
