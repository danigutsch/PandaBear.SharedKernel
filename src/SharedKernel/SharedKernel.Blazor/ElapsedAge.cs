// Adapted from ViajantesTurismo. See NOTICE.ViajantesTurismo.txt for the MIT license and attribution.

using System.Globalization;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;

namespace SharedKernel.Blazor;

/// <summary>
/// Shows how long ago something happened as of a moment that the server observed, such as the age of the oldest item in a queue, in a
/// <c>time</c> element whose <c>datetime</c> is the moment itself.
/// </summary>
/// <remarks>
/// The age is the difference between <see cref="ObservedAt"/> and <see cref="Timestamp"/>, never the clock of this page, so the same
/// answer reads the same on every render. It shows <see cref="ElapsedAgeTexts.Missing"/> when either is missing or the timestamp is after
/// the observation, because a negative age would be wrong. Extra attributes, such as <c>class</c>, are applied to the <c>time</c> element.
/// </remarks>
public sealed class ElapsedAge : ComponentBase
{
    /// <summary>Gets or sets when the thing happened.</summary>
    [Parameter]
    public DateTimeOffset? Timestamp { get; set; }

    /// <summary>Gets or sets when the server observed it.</summary>
    [Parameter]
    public DateTimeOffset? ObservedAt { get; set; }

    /// <summary>Gets or sets the copy; English when <see langword="null"/>.</summary>
    [Parameter]
    public ElapsedAgeTexts? Texts { get; set; }

    /// <summary>Gets or sets additional attributes applied to the <c>time</c> element.</summary>
    [Parameter(CaptureUnmatchedValues = true)]
    public IReadOnlyDictionary<string, object>? AdditionalAttributes { get; set; }

    /// <inheritdoc />
    protected override void BuildRenderTree(RenderTreeBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        var texts = Texts ?? new ElapsedAgeTexts();
        if (Timestamp is not { } timestamp || ObservedAt is not { } observed || timestamp > observed)
        {
            builder.AddContent(0, texts.Missing);
            return;
        }

        var age = observed - timestamp;
        builder.OpenElement(1, "time");
        builder.AddMultipleAttributes(2, AdditionalAttributes);
        builder.AddAttribute(3, "datetime", timestamp.ToString("O", CultureInfo.InvariantCulture));
        builder.AddContent(
            4,
            age.Days > 0
                ? string.Format(CultureInfo.CurrentCulture, texts.DaysFormat, age.Days, age.Hours, age.Minutes)
                : string.Format(CultureInfo.CurrentCulture, texts.HoursFormat, age.Hours, age.Minutes));
        builder.CloseElement();
    }
}
