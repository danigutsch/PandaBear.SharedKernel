using System.Globalization;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;

namespace SharedKernel.Blazor.Consent.Tests.System.Caching;

/// <summary>The statically rendered page of the caching tests: the Google tag and the Meta Pixel in the head, the consent banner in the body.</summary>
public sealed class TaggedDocument : ComponentBase
{
    private static readonly ConsentTexts English = ConsentTexts.For(new CultureInfo("en"));

    /// <inheritdoc />
    protected override void BuildRenderTree(RenderTreeBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.AddMarkupContent(0, "<!DOCTYPE html>");
        builder.OpenElement(1, "html");
        builder.AddAttribute(2, "lang", "en");
        builder.OpenElement(3, "head");
        builder.AddMarkupContent(4, "<meta charset=\"utf-8\"><title>Tagged page</title>");
        builder.OpenComponent<GoogleTag>(5);
        builder.CloseComponent();
        builder.OpenComponent<MetaPixel>(6);
        builder.CloseComponent();
        builder.CloseElement();
        builder.OpenElement(7, "body");
        builder.OpenComponent<ConsentBanner>(8);
        builder.AddComponentParameter(9, nameof(ConsentBanner.Texts), English);
        builder.CloseComponent();
        builder.AddMarkupContent(10, "<main><h1>Tagged page</h1></main>");
        builder.CloseElement();
        builder.CloseElement();
    }
}
