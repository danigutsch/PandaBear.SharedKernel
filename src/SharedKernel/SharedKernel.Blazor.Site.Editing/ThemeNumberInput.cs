using System.Globalization;

namespace SharedKernel.Blazor.Site.Editing;

/// <summary>The text state and keyboard of one number field of a <see cref="ThemeEditor" />; the editor disposes the state.</summary>
/// <param name="texts">Gets the texts of the editor, which can change while it is shown.</param>
/// <param name="label">Gets the label of the field.</param>
/// <param name="example">A valid number to show in the error.</param>
/// <param name="mayBeNegative"><see langword="true" /> when the field accepts a minus sign.</param>
internal sealed class ThemeNumberInput(Func<ThemeEditorTexts> texts, Func<string> label, string example, bool mayBeNegative)
{
    /// <summary>Gets the typed text and its parse error.</summary>
    public ParsedTextInputState<decimal?> State { get; } =
        new(static value => value?.ToString(CultureInfo.InvariantCulture), text => Parse(text, texts, label, example));

    /// <summary>Gets the <c>inputmode</c> of the control; <see langword="null" /> for the full keyboard of a value that may be negative.</summary>
    public string? InputMode { get; } = mayBeNegative ? null : "decimal";

    private static (decimal? Value, string? Error) Parse(string text, Func<ThemeEditorTexts> texts, Func<string> label, string example)
    {
        var trimmed = text.Trim();
        if (trimmed.Length == 0)
        {
            return (null, null);
        }

        return decimal.TryParse(trimmed.Replace(',', '.'), NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var number)
            ? (number, null)
            : (null, texts().NotANumber(WithoutUnit(label()), example));
    }

    private static string WithoutUnit(string label) => label.IndexOf(" (", StringComparison.Ordinal) is var open and > 0 ? label[..open] : label;
}
