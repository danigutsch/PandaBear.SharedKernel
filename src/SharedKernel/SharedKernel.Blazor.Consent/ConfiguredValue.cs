using Microsoft.AspNetCore.Components;

namespace SharedKernel.Blazor.Consent;

/// <summary>Renders a value of the operator profile.</summary>
internal static class ConfiguredValue
{
    /// <summary>Renders a configured value, or a visible marker when it is missing.</summary>
    /// <param name="value">The value.</param>
    /// <param name="words">The words of the marker.</param>
    /// <returns>The markup.</returns>
    public static RenderFragment Render(string? value, ConsentTexts words) => builder =>
    {
        if (!string.IsNullOrWhiteSpace(value))
        {
            builder.AddContent(0, value);
            return;
        }

        builder.OpenElement(1, "mark");
        builder.AddAttribute(2, "class", "privacy-notice__missing");
        builder.AddContent(3, words.Get(NoticeKeys.NotConfigured));
        builder.CloseElement();
    };
}
