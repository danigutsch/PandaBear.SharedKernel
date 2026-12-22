namespace SharedKernel.Blazor.Site.Editing.Tests.Unit;

/// <summary>Assertions on a rendered theme editor.</summary>
internal static class ThemeEditorShouldExtensions
{
    /// <summary>Asserts the texts of the options of a select, in order.</summary>
    /// <param name="editor">The rendered editor.</param>
    /// <param name="field">The field path.</param>
    /// <param name="options">The expected texts.</param>
    public static void ShouldOffer(this ThemeEditorScenario editor, string field, params string[] options) =>
        editor.Cut.FindAll($"{ThemeEditorRendering.Selector(field)} option").Select(option => option.TextContent).ToArray().ShouldBe(options);

    /// <summary>Asserts the value a control shows.</summary>
    /// <param name="editor">The rendered editor.</param>
    /// <param name="field">The field path.</param>
    /// <param name="value">The expected value.</param>
    public static void ShouldShowValue(this ThemeEditorScenario editor, string field, string value) =>
        editor.Control(field).GetAttribute("value").ShouldBe(value);

    /// <summary>Asserts the message shown under the control of a field.</summary>
    /// <param name="editor">The rendered editor.</param>
    /// <param name="field">The field path.</param>
    /// <param name="message">The expected message.</param>
    public static void ShouldShowError(this ThemeEditorScenario editor, string field, string message) =>
        editor.Cut.Find($"{ThemeEditorRendering.Selector(field)}-error").TextContent.ShouldBe(message);
}
