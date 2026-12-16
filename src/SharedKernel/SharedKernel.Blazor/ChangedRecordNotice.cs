// Adapted from ViajantesTurismo. See NOTICE.ViajantesTurismo.txt for the MIT license and attribution.

using System.Globalization;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;

namespace SharedKernel.Blazor;

/// <summary>
/// Tells the user that an edit stored nothing because someone else changed the record after the page loaded it
/// (<see cref="HttpClients.RecordEdit{TRequest}.ChangedByOthers"/>), and links to the current record.
/// </summary>
/// <remarks>
/// Renders a <c>div</c> with <c>role="alert"</c> while <see cref="Show"/> is <see langword="true"/>; extra attributes, such as
/// <c>class</c>, are applied to it. The link opens a new tab with <c>rel="noopener"</c>, so the typed values stay on this page.
/// </remarks>
public sealed class ChangedRecordNotice : ComponentBase
{
    /// <summary>Gets or sets whether the last save stored nothing because someone else changed the record.</summary>
    [Parameter]
    [EditorRequired]
    public bool Show { get; set; }

    /// <summary>Gets or sets the plain name of the record, such as "tour", put into the texts.</summary>
    [Parameter]
    [EditorRequired]
    public string RecordName { get; set; } = string.Empty;

    /// <summary>Gets or sets the page that shows the current record.</summary>
    [Parameter]
    [EditorRequired]
    public string RecordHref { get; set; } = string.Empty;

    /// <summary>Gets or sets the copy of the notice; English when <see langword="null"/>.</summary>
    [Parameter]
    public ChangedRecordNoticeTexts? Texts { get; set; }

    /// <summary>Gets or sets additional attributes applied to the notice.</summary>
    [Parameter(CaptureUnmatchedValues = true)]
    public IReadOnlyDictionary<string, object>? AdditionalAttributes { get; set; }

    /// <inheritdoc />
    protected override void OnParametersSet()
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(RecordName);
        ArgumentException.ThrowIfNullOrWhiteSpace(RecordHref);
    }

    /// <inheritdoc />
    protected override void BuildRenderTree(RenderTreeBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        if (!Show)
        {
            return;
        }

        var texts = Texts ?? new ChangedRecordNoticeTexts();
        builder.OpenElement(0, "div");
        builder.AddMultipleAttributes(1, AdditionalAttributes);
        builder.AddAttribute(2, "role", "alert");
        builder.AddContent(3, string.Format(CultureInfo.CurrentCulture, texts.MessageFormat, RecordName));
        builder.AddContent(4, " ");
        builder.OpenElement(5, "a");
        builder.AddAttribute(6, "href", RecordHref);
        builder.AddAttribute(7, "target", "_blank");
        builder.AddAttribute(8, "rel", "noopener");
        builder.AddContent(9, string.Format(CultureInfo.CurrentCulture, texts.LinkFormat, RecordName));
        builder.CloseElement();
        builder.AddContent(10, string.Format(CultureInfo.CurrentCulture, texts.AfterLinkFormat, RecordName));
        builder.CloseElement();
    }
}
