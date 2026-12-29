using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.AspNetCore.Components.Web;

namespace SharedKernel.ServiceDefaults.Tests.Component.Browser;

/// <summary>
/// A statically rendered document at <c>/</c> with one Interactive Server component, <see cref="ClickCounter"/>, and the Blazor script,
/// so a browser that opens it holds a circuit over a WebSocket.
/// </summary>
[Route("/")]
public sealed class InteractiveDocument : ComponentBase
{
    /// <inheritdoc />
    protected override void BuildRenderTree(RenderTreeBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.AddMarkupContent(0, "<!DOCTYPE html>");
        builder.OpenElement(1, "html");
        builder.AddAttribute(2, "lang", "en");
        builder.AddMarkupContent(3, "<head><meta charset=\"utf-8\"><title>Interactive page</title><base href=\"/\"></head>");
        builder.OpenElement(4, "body");
        builder.OpenComponent<ClickCounter>(5);
        builder.AddComponentRenderMode(new InteractiveServerRenderMode(prerender: false));
        builder.CloseComponent();
        builder.AddMarkupContent(6, "<script src=\"_framework/blazor.web.js\"></script>");
        builder.CloseElement();
        builder.CloseElement();
    }
}
