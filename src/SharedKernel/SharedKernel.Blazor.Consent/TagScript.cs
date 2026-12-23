using Microsoft.AspNetCore.Components.Rendering;

namespace SharedKernel.Blazor.Consent;

/// <summary>Writes the script elements of a tag component.</summary>
internal static class TagScript
{
    /// <summary>Writes the inline script, then the script that loads the tag when there is one.</summary>
    /// <param name="builder">The builder.</param>
    /// <param name="nonce">The validated nonce, or <see langword="null" />.</param>
    /// <param name="inline">The script text, built from validated values only.</param>
    /// <param name="source">The address of the tag script, or <see langword="null" /> for none.</param>
    public static void Render(RenderTreeBuilder builder, string? nonce, string inline, string? source)
    {
        builder.OpenElement(0, "script");
        builder.AddAttribute(1, "nonce", nonce);
        builder.AddMarkupContent(2, inline);
        builder.CloseElement();
        if (source is not null)
        {
            builder.OpenElement(3, "script");
            builder.AddAttribute(4, "async", true);
            builder.AddAttribute(5, "src", source);
            builder.AddAttribute(6, "nonce", nonce);
            builder.CloseElement();
        }
    }

    /// <summary>Requires a nonce to be base64 or base64url text.</summary>
    /// <param name="nonce">The nonce, or <see langword="null" />.</param>
    /// <exception cref="ArgumentException">The nonce is not base64 or base64url text.</exception>
    public static void RequireNonce(string? nonce)
    {
        if (nonce is not null && !TagValue.IsNonce(nonce))
        {
            throw new ArgumentException("The nonce is not a base64 or base64url text of 8 to 128 characters.", nameof(nonce));
        }
    }
}
