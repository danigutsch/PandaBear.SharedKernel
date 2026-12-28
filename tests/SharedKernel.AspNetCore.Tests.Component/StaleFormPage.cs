using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.AspNetCore.Components.Rendering;

namespace SharedKernel.AspNetCore.Tests.Component;

/// <summary>
/// A statically rendered page with one form named <c>order</c>. It answers under <c>/orders</c> and under every other path, so a test
/// can post to a path that a browser would read as another host. It shows <c>saved</c> after the form was submitted.
/// </summary>
[Route("/orders")]
[Route("/{*rest}")]
public sealed class StaleFormPage : ComponentBase
{
    /// <summary>The name of the form.</summary>
    public const string FormName = "order";

    private bool _saved;

    /// <summary>Gets or sets the rest of a path outside <c>/orders</c>.</summary>
    [Parameter]
    public string? Rest { get; set; }

    /// <inheritdoc />
    protected override void BuildRenderTree(RenderTreeBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.OpenElement(0, "form");
        builder.AddAttribute(1, "method", "post");
        builder.AddAttribute(2, "onsubmit", EventCallback.Factory.Create<EventArgs>(this, () => _saved = true));
        builder.AddNamedEvent("onsubmit", FormName);
        builder.OpenComponent<AntiforgeryToken>(3);
        builder.CloseComponent();
        builder.AddContent(4, _saved ? "saved" : "new");
        builder.CloseElement();
    }
}
