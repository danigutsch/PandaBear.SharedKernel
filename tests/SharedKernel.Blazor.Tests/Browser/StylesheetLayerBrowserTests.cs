namespace SharedKernel.Blazor.Tests.Browser;

/// <summary>
/// Tests in Chromium that a rule of an app wins over a rule of a shipped stylesheet. The app rule has the same selector and comes
/// first in the page, so it wins only because the shipped rule is in a cascade layer. They skip when the browser is not installed.
/// </summary>
[Testing.TestScope(Testing.TestScope.System)]
public sealed class StylesheetLayerBrowserTests(ChromiumFixture chromium) : IClassFixture<ChromiumFixture>
{
    [ChromiumFact]
    public async Task An_app_rule_overrides_the_touch_target_of_the_admin_baseline()
    {
        // Act
        var shipped = await chromium.Browser.ComputedStyle(Stylesheets.Admin, string.Empty, "<button id=\"probe\" type=\"button\">Save</button>", "minHeight");
        var overridden = await chromium.Browser.ComputedStyle(Stylesheets.Admin, "button { min-height: 16px; }", "<button id=\"probe\" type=\"button\">Save</button>", "minHeight");

        // Assert
        shipped.ShouldBe("44px");
        overridden.ShouldBe("16px");
    }

    [ChromiumFact]
    public async Task An_app_rule_overrides_the_toast_position_of_the_component_styles()
    {
        // Act
        var shipped = await chromium.Browser.ComputedStyle(Stylesheets.Components, string.Empty, "<div id=\"probe\" class=\"toast-container\"></div>", "position");
        var overridden = await chromium.Browser.ComputedStyle(Stylesheets.Components, ".toast-container { position: static; }", "<div id=\"probe\" class=\"toast-container\"></div>", "position");

        // Assert
        shipped.ShouldBe("fixed");
        overridden.ShouldBe("static");
    }
}
