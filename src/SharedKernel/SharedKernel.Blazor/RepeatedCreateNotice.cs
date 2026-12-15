// Adapted from ViajantesTurismo. See NOTICE.ViajantesTurismo.txt for the MIT license and attribution.

using System.Globalization;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using SharedKernel.HttpClients;

namespace SharedKernel.Blazor;

/// <summary>
/// Tells the user that the latest values of a create form are not stored because the API already had the record, and links to that
/// record. It reads the <see cref="RepeatedCreate{TRequest}.Status"/> of the form and renders nothing for
/// <see cref="RepeatedCreateStatus.None"/>.
/// </summary>
/// <remarks>
/// Renders a <c>div</c> with <c>role="alert"</c>. Extra attributes, such as <c>class</c>, are applied to it. The link is shown when the
/// form cannot save the changes itself (<see cref="CanSave"/> is <see langword="false"/>) or when someone else changed the record.
/// A link that opens a new tab carries <c>rel="noopener"</c>. The record name and address are caller-supplied; the address is never
/// taken from the API response text.
/// </remarks>
public sealed class RepeatedCreateNotice : ComponentBase
{
    /// <summary>Gets or sets whether the latest values of the form are stored.</summary>
    [Parameter]
    [EditorRequired]
    public RepeatedCreateStatus Status { get; set; }

    /// <summary>Gets or sets the plain name of the record, such as "tour", put into the texts.</summary>
    [Parameter]
    [EditorRequired]
    public string RecordName { get; set; } = string.Empty;

    /// <summary>Gets or sets the page or the row that shows the existing record.</summary>
    [Parameter]
    [EditorRequired]
    public string RecordHref { get; set; } = string.Empty;

    /// <summary>Gets or sets whether the form can save the changes to the existing record.</summary>
    [Parameter]
    public bool CanSave { get; set; }

    /// <summary>Gets or sets whether the existing record opens in a new tab, so that the typed values stay on this page.</summary>
    [Parameter]
    public bool OpensNewTab { get; set; } = true;

    /// <summary>Gets or sets the copy of the notice; English when <see langword="null"/>.</summary>
    [Parameter]
    public RepeatedCreateNoticeTexts? Texts { get; set; }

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

        if (Status == RepeatedCreateStatus.None)
        {
            return;
        }

        var texts = Texts ?? new RepeatedCreateNoticeTexts();
        var message = Status == RepeatedCreateStatus.ChangedByOthers
            ? texts.ChangedByOthersFormat
            : CanSave ? texts.EarlierVersionCanSaveFormat : texts.EarlierVersionFormat;
        var canOpen = !CanSave || Status == RepeatedCreateStatus.ChangedByOthers;

        builder.OpenElement(0, "div");
        builder.AddMultipleAttributes(1, AdditionalAttributes);
        builder.AddAttribute(2, "role", "alert");
        builder.AddContent(3, string.Format(CultureInfo.CurrentCulture, message, RecordName));
        if (canOpen)
        {
            builder.AddContent(4, " ");
            builder.OpenElement(5, "a");
            builder.AddAttribute(6, "href", RecordHref);
            if (OpensNewTab)
            {
                builder.AddAttribute(7, "target", "_blank");
                builder.AddAttribute(8, "rel", "noopener");
            }

            builder.AddContent(9, string.Format(CultureInfo.CurrentCulture, OpensNewTab ? texts.OpenInNewTabFormat : texts.GoToFormat, RecordName));
            builder.CloseElement();
        }

        builder.CloseElement();
    }
}
