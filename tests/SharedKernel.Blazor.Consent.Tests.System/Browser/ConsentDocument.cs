using System.Globalization;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;

namespace SharedKernel.Blazor.Consent.Tests.System.Browser;

/// <summary>
/// The statically rendered page of the browser tests: the consent banner first in the document, then a main region and a footer link to
/// the preferences. At <c>/</c> the main region only greets; at <c>/preferences</c> it holds the preferences form and the cookie policy.
/// </summary>
[Route("/")]
[Route("/preferences")]
public sealed class ConsentDocument : ComponentBase
{
    private static readonly ConsentTexts English = ConsentTexts.For(new CultureInfo("en"));

    /// <summary>Gets or sets the navigation manager.</summary>
    [Inject]
    public NavigationManager Navigation { get; set; } = default!;

    /// <inheritdoc />
    protected override void BuildRenderTree(RenderTreeBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        var preferences = Navigation.ToBaseRelativePath(Navigation.Uri).StartsWith("preferences", StringComparison.Ordinal);
        builder.AddMarkupContent(0, "<!DOCTYPE html>");
        builder.OpenElement(1, "html");
        builder.AddAttribute(2, "lang", "en");
        builder.AddMarkupContent(3, "<head><meta charset=\"utf-8\"><meta name=\"viewport\" content=\"width=device-width, initial-scale=1\"><title>Consent demo</title><base href=\"/\"><link rel=\"stylesheet\" href=\"_content/PandaBear.SharedKernel.Blazor.Consent/consent.css\"></head>");
        builder.OpenElement(4, "body");
        builder.OpenComponent<ConsentBanner>(5);
        builder.AddComponentParameter(6, nameof(ConsentBanner.Texts), English);
        builder.CloseComponent();
        builder.OpenElement(7, "main");
        builder.AddMarkupContent(8, "<h1>Consent demo</h1>");
        if (preferences)
        {
            builder.OpenComponent<ConsentPreferences>(9);
            builder.AddComponentParameter(10, nameof(ConsentPreferences.Texts), English);
            builder.CloseComponent();
            builder.OpenComponent<CookiePolicyTable>(11);
            builder.AddComponentParameter(12, nameof(CookiePolicyTable.Texts), English);
            builder.CloseComponent();
        }
        else
        {
            builder.AddMarkupContent(13, "<p>A page that stays usable whatever the visitor decides.</p>");
        }

        builder.CloseElement();
        builder.AddMarkupContent(14, "<footer><a href=\"preferences\">Cookie preferences</a></footer>");
        builder.CloseElement();
        builder.CloseElement();
    }
}
