using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;

namespace SharedKernel.Blazor;

/// <summary>The common markup of a form field.</summary>
internal sealed class FormFieldMarkup
{
    /// <summary>Gets the control ID, or <see langword="null"/> to render only the messages.</summary>
    public required string? InputId { get; init; }

    /// <summary>Gets the label text.</summary>
    public required string? Label { get; init; }

    /// <summary>Gets the IDs of other elements that describe the control.</summary>
    public string? DescribedBy { get; init; }

    /// <summary>Gets the help text displayed beneath the control.</summary>
    public string? Help { get; init; }

    /// <summary>Gets a value indicating whether the label follows the control on the same line.</summary>
    public bool Inline { get; init; }

    /// <summary>Gets a value indicating whether the label and the control state that the form needs a value.</summary>
    public bool Required { get; init; }

    /// <summary>Gets the control, which receives its accessibility attributes.</summary>
    public required RenderFragment<IReadOnlyDictionary<string, object>>? Control { get; init; }

    /// <summary>Renders the label, control, help and messages, or only messages when there is no control ID.</summary>
    internal void Render(RenderTreeBuilder builder, IReadOnlyList<string> messages)
    {
        if (InputId is not null)
        {
            var helpId = Help is null ? null : InputId + "-help";
            var attributes = ControlAttributes(InputId, messages.Count, helpId);
            if (Inline)
            {
                builder.OpenElement(0, "p");
                builder.AddContent(1, Control, attributes);
                builder.OpenElement(2, "label");
                builder.AddAttribute(3, "class", "inline");
                builder.AddAttribute(4, "for", InputId);
                builder.AddContent(5, Label);
                builder.CloseElement();
                builder.CloseElement();
            }
            else
            {
                builder.OpenElement(6, "label");
                builder.AddAttribute(7, "for", InputId);
                builder.AddContent(8, Label);
                if (Required)
                {
                    builder.AddMarkupContent(9, " <span class=\"required-mark\" aria-hidden=\"true\">*</span>");
                }

                builder.CloseElement();
                builder.AddContent(10, Control, attributes);
            }

            if (helpId is not null)
            {
                builder.OpenElement(11, "p");
                builder.AddAttribute(12, "id", helpId);
                builder.AddAttribute(13, "class", "help");
                builder.AddContent(14, Help);
                builder.CloseElement();
            }
        }

        for (var index = 0; index < messages.Count; index++)
        {
            builder.OpenElement(15, "div");
            builder.AddAttribute(16, "id", InputId is null ? null : MessageId(InputId, index));
            builder.AddAttribute(17, "class", "validation-message");
            builder.AddContent(18, messages[index]);
            builder.CloseElement();
        }
    }

    private Dictionary<string, object> ControlAttributes(string inputId, int messageCount, string? helpId)
    {
        var ids = Enumerable.Range(0, messageCount).Select(index => MessageId(inputId, index))
            .Prepend(helpId).Prepend(DescribedBy?.Trim()).Where(id => !string.IsNullOrEmpty(id));
        var description = string.Join(' ', ids);
        var attributes = new Dictionary<string, object>(StringComparer.Ordinal);
        if (description.Length > 0)
        {
            attributes["aria-describedby"] = description;
        }

        if (messageCount > 0)
        {
            attributes["aria-invalid"] = "true";
        }

        if (Required)
        {
            attributes["aria-required"] = "true";
        }

        return attributes;
    }

    private static string MessageId(string inputId, int index) => index == 0 ? inputId + "-error" : $"{inputId}-error-{index + 1}";
}
