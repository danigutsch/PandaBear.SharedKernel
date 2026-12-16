using SharedKernel.Blazor.Site.Theming;
using SharedKernel.Branding;

namespace SharedKernel.Blazor.Site.Tests.Theming;

/// <summary>Tests the mapping of Branding settings onto a site theme.</summary>
[Testing.TestScope(Testing.TestScope.Unit)]
public sealed class BrandingSiteThemeTests
{
    private static readonly string[] AllowedFonts = ["Inter", "Georgia"];

    [Fact]
    public void Valid_settings_become_the_light_colours_of_the_theme()
    {
        // Arrange
        var settings = BrandingSettingsFixtures.Create(primary: " #1F4E79 ");

        // Act
        var theme = BrandingSiteTheme.Create(settings, AllowedFonts).ShouldBeSuccess();

        // Assert
        theme.Colors.Primary.Light.Value.ShouldBe("#1f4e79");
        theme.Colors.Accent.Light.Value.ShouldBe("#8a3a00");
        theme.Colors.Surface.Light.Value.ShouldBe("#ffffff");
        theme.Colors.Text.Light.Value.ShouldBe("#1a1a1a");
    }

    [Fact]
    public void The_dark_values_and_the_other_colours_come_from_the_default_theme()
    {
        // Arrange
        var defaults = SiteTheme.Default.Colors;

        // Act
        var theme = BrandingSiteTheme.Create(BrandingSettingsFixtures.Create(), AllowedFonts).ShouldBeSuccess();

        // Assert
        theme.Colors.Primary.Dark.ShouldBe(defaults.Primary.Dark);
        theme.Colors.Accent.Dark.ShouldBe(defaults.Accent.Dark);
        theme.Colors.Text.Dark.ShouldBe(defaults.Text.Dark);
        theme.Colors.Surface.Dark.ShouldBe(defaults.Surface.Dark);
        theme.Colors.Muted.ShouldBe(defaults.Muted);
        theme.Colors.Border.ShouldBe(defaults.Border);
        theme.Colors.Focus.ShouldBe(defaults.Focus);
    }

    [Fact]
    public void The_heading_font_sets_every_heading_and_the_body_font_sets_the_body()
    {
        // Arrange & Act
        var theme = BrandingSiteTheme.Create(BrandingSettingsFixtures.Create(headingFont: "Georgia", bodyFont: "Inter"), AllowedFonts).ShouldBeSuccess();

        // Assert
        TypographyRole[] headings = [TypographyRole.H1, TypographyRole.H2, TypographyRole.H3, TypographyRole.H4, TypographyRole.H5, TypographyRole.H6];
        foreach (var role in headings)
        {
            theme.Typography[role].Fallback.ShouldBe(GenericFontFamily.Serif);
        }

        theme.Typography[TypographyRole.Body].Fallback.ShouldBe(GenericFontFamily.SansSerif);
    }

    [Fact]
    public void Invalid_colours_and_fonts_are_reported_on_the_settings_fields_together()
    {
        // Arrange
        var settings = BrandingSettingsFixtures.Create(primary: "blue", accent: "", background: "#12345", text: "rgb(0,0,0)", headingFont: "Comic Sans", bodyFont: "");

        // Act
        var errors = BrandingSiteTheme.Create(settings, AllowedFonts).FieldErrors();

        // Assert
        errors.Keys.Order().ToArray().ShouldBe(
        [
            nameof(BrandingSettingsDto.AccentColor),
            nameof(BrandingSettingsDto.BackgroundColor),
            nameof(BrandingSettingsDto.BodyFontFamily),
            nameof(BrandingSettingsDto.HeadingFontFamily),
            nameof(BrandingSettingsDto.PrimaryColor),
            nameof(BrandingSettingsDto.TextColor)
        ]);
        errors[nameof(BrandingSettingsDto.PrimaryColor)].ShouldBe(["Use a #RRGGBB hex colour."]);
        errors[nameof(BrandingSettingsDto.HeadingFontFamily)].ShouldBe(["Use one of: Inter, Georgia."]);
    }

    [Fact]
    public void Text_that_does_not_contrast_with_the_background_is_reported_on_the_text_colour()
    {
        // Arrange
        var settings = BrandingSettingsFixtures.Create(background: "#FFFFFF", text: "#EEEEEE");

        // Act
        var errors = BrandingSiteTheme.Create(settings, AllowedFonts).FieldErrors();

        // Assert
        errors.ContainsKey(nameof(BrandingSettingsDto.TextColor)).ShouldBeTrue();
    }

    [Theory]
    [InlineData("#FFFF99", "#8A3A00", "#FFFFFF", "#1A1A1A", nameof(BrandingSettingsDto.PrimaryColor))]
    [InlineData("#1F4E79", "#FFFF99", "#FFFFFF", "#1A1A1A", nameof(BrandingSettingsDto.AccentColor))]
    [InlineData("#1F4E79", "#8A3A00", "#000000", "#1A1A1A", nameof(BrandingSettingsDto.TextColor))]
    public void A_colour_that_breaks_a_contrast_rule_is_reported_on_the_field_that_chose_it(
        string primary, string accent, string background, string text, string field)
    {
        // Arrange
        var settings = BrandingSettingsFixtures.Create(primary: primary, accent: accent, background: background, text: text);

        // Act
        var errors = BrandingSiteTheme.Create(settings, AllowedFonts).FieldErrors();

        // Assert
        errors.ContainsKey(field).ShouldBeTrue();
    }

    [Fact]
    public void A_draft_accepts_unreadable_text_that_the_final_theme_refuses()
    {
        // Arrange
        var settings = BrandingSettingsFixtures.Create(background: "#FFFFFF", text: "#EEEEEE");

        // Act
        var draft = BrandingSiteTheme.CreateDraft(settings, AllowedFonts);
        var final = BrandingSiteTheme.Create(settings, AllowedFonts);

        // Assert
        draft.IsSuccess.ShouldBeTrue();
        final.IsFailure.ShouldBeTrue();
    }

    [Fact]
    public void A_draft_still_refuses_values_that_are_not_colours()
    {
        // Arrange
        var settings = BrandingSettingsFixtures.Create(primary: "nope");

        // Act
        var errors = BrandingSiteTheme.CreateDraft(settings, AllowedFonts).FieldErrors();

        // Assert
        errors.ContainsKey(nameof(BrandingSettingsDto.PrimaryColor)).ShouldBeTrue();
    }

    [Fact]
    public void Validation_succeeds_for_settings_that_map_onto_a_theme()
    {
        // Arrange & Act
        var result = BrandingSiteTheme.Validate(BrandingSettingsFixtures.Create(), AllowedFonts);

        // Assert
        result.IsSuccess.ShouldBeTrue();
    }

    [Fact]
    public void Validation_carries_the_field_errors_of_settings_that_do_not_map_onto_a_theme()
    {
        // Arrange
        var settings = BrandingSettingsFixtures.Create(accent: "teal", bodyFont: "Papyrus");

        // Act
        var result = BrandingSiteTheme.Validate(settings, AllowedFonts);

        // Assert
        result.IsFailure.ShouldBeTrue();
        result.ErrorDetails.ShouldNotBeNull().ValidationErrors.ShouldNotBeNull().Keys.Order().ToArray().ShouldBe(
            [nameof(BrandingSettingsDto.AccentColor), nameof(BrandingSettingsDto.BodyFontFamily)]);
    }

    [Theory]
    [InlineData("Georgia", GenericFontFamily.Serif)]
    [InlineData("georgia", GenericFontFamily.Serif)]
    [InlineData(" Inter ", GenericFontFamily.SansSerif)]
    public void An_allowed_font_family_has_its_generic_fallback_ignoring_case_and_padding(string family, GenericFontFamily expected)
    {
        // Arrange & Act
        var fallback = BrandingSiteTheme.FontFallback(family, AllowedFonts);

        // Assert
        fallback.ShouldBe(expected);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("Comic Sans")]
    public void A_font_family_that_is_not_allowed_has_no_fallback(string? family)
    {
        // Arrange & Act
        var fallback = BrandingSiteTheme.FontFallback(family, AllowedFonts);

        // Assert
        fallback.ShouldBeNull();
    }

    [Fact]
    public void Looking_up_a_fallback_requires_the_allowed_families()
    {
        // Arrange & Act
        Action act = () => BrandingSiteTheme.FontFallback("Inter", null!);

        // Assert
        act.ShouldThrow<ArgumentNullException>();
    }

    [Fact]
    public void Creating_a_theme_requires_the_settings_and_the_allowed_families()
    {
        // Arrange & Act
        Action withoutSettings = () => BrandingSiteTheme.Create(null!, AllowedFonts);
        Action withoutFonts = () => BrandingSiteTheme.Create(BrandingSettingsFixtures.Create(), null!);

        // Assert
        withoutSettings.ShouldThrow<ArgumentNullException>();
        withoutFonts.ShouldThrow<ArgumentNullException>();
    }
}
