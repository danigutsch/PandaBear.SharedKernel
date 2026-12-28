using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;

namespace SharedKernel.Blazor;

/// <summary>
/// A link that is the first focusable element of the page and moves keyboard focus past the header to the main content.
/// The host renders the target, for example <c>&lt;main id="main-content" tabindex="-1"&gt;</c>.
/// </summary>
/// <remarks>
/// The link carries the path and query of the current page, without scheme or host, and not a bare <c>#fragment</c>, because a
/// bare fragment resolves against <c>&lt;base href&gt;</c>, which Blazor hosts set to the site root, and would leave the page. <c>target="_top"</c> keeps the browser
/// from treating the link as a navigation that Blazor intercepts. Extra attributes are applied to the link and cannot replace its
/// <c>href</c>, <c>target</c> or <c>class</c>, which is <c>skip-link</c>.
/// </remarks>
public sealed class SkipLink : ComponentBase
{
    /// <summary>Gets or sets the id of the element to skip to, without <c>#</c>.</summary>
    [Parameter]
    public string TargetId { get; set; } = "main-content";

    /// <summary>Gets or sets the link text, for example "Skip to content". Caller-supplied so it can be localized.</summary>
    [Parameter]
    [EditorRequired]
    public RenderFragment? ChildContent { get; set; }

    /// <summary>Gets or sets additional attributes applied to the link.</summary>
    [Parameter(CaptureUnmatchedValues = true)]
    public IReadOnlyDictionary<string, object>? AdditionalAttributes { get; set; }

    [Inject]
    private NavigationManager Navigation { get; set; } = default!;

    private string Href
    {
        get
        {
            // WHY: Only the path and query of the page are used: the request's host is attacker-controlled when the host does not enforce
            // allowed hosts, and a leading "//" would make the link scheme-relative.
            var pathAndQuery = new Uri(Navigation.Uri, UriKind.Absolute).PathAndQuery;
            return "/" + pathAndQuery.TrimStart('/') + "#" + Uri.EscapeDataString(TargetId);
        }
    }

    /// <inheritdoc />
    protected override void OnParametersSet() => ArgumentException.ThrowIfNullOrWhiteSpace(TargetId);

    /// <inheritdoc />
    protected override void BuildRenderTree(RenderTreeBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.OpenElement(0, "a");
        builder.AddMultipleAttributes(1, AdditionalAttributes);
        builder.AddAttribute(2, "href", Href);
        builder.AddAttribute(3, "target", "_top");
        builder.AddAttribute(4, "class", "skip-link");
        builder.AddContent(5, ChildContent);
        builder.CloseElement();
    }
}
