using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.AspNetCore.Components.Web;

namespace SharedKernel.ServiceDefaults.Tests.Component.Browser;

/// <summary>An interactive component with a button that counts its clicks, which only a live circuit can do.</summary>
public sealed class ClickCounter : ComponentBase
{
    private int _clicks;

    /// <inheritdoc />
    protected override void BuildRenderTree(RenderTreeBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.OpenElement(0, "button");
        builder.AddAttribute(1, "type", "button");
        builder.AddAttribute(2, "onclick", EventCallback.Factory.Create<MouseEventArgs>(this, () => _clicks++));
        builder.AddContent(3, "Clicks: ");
        builder.AddContent(4, _clicks);
        builder.CloseElement();
    }
}
