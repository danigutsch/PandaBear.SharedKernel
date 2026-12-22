using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Forms;

namespace SharedKernel.Blazor.Site.Editing.Tests.Unit;

/// <summary>A theme editor rendered in a new form, which counts the changes it raises.</summary>
internal sealed class ThemeEditorScenario
{
    private int _changes;

    private ThemeEditorScenario(
        BunitContext context, ThemeEditorModel model, IReadOnlyList<ThemeFontOption>? fonts, ThemeEditorTexts? texts)
    {
        Model = model;
        Cut = context.RenderEditor(Form, model, fonts, texts, () => _changes++);
    }

    /// <summary>Gets the edit context of the form.</summary>
    public EditContext Form { get; } = new(new object());

    /// <summary>Gets the edited theme fields.</summary>
    public ThemeEditorModel Model { get; }

    /// <summary>Gets the rendered tree.</summary>
    public IRenderedComponent<CascadingValue<EditContext>> Cut { get; }

    /// <summary>Gets how often the editor raised a change.</summary>
    public int Changes => _changes;

    /// <summary>Renders the editor of the default theme.</summary>
    /// <param name="context">The test context.</param>
    /// <param name="fonts">The offered font families.</param>
    /// <param name="texts">The texts, or the defaults.</param>
    /// <param name="model">The fields of the default theme to edit, when the test prepared them.</param>
    /// <returns>The rendered editor.</returns>
    public static ThemeEditorScenario DefaultTheme(
        BunitContext context, IReadOnlyList<ThemeFontOption>? fonts = null, ThemeEditorTexts? texts = null, ThemeEditorModel? model = null) =>
        new(context, model ?? ThemeEditorRendering.DefaultModel(), fonts, texts);

    /// <summary>Renders the editor of fields in which nothing is set.</summary>
    /// <param name="context">The test context.</param>
    /// <returns>The rendered editor.</returns>
    public static ThemeEditorScenario NothingSet(BunitContext context) => new(context, new ThemeEditorModel(), null, null);

    /// <summary>Gets the control or group of a field path.</summary>
    /// <param name="field">The field path.</param>
    /// <returns>The element.</returns>
    public AngleSharp.Dom.IElement Control(string field) => Cut.Find(ThemeEditorRendering.Selector(field));

    /// <summary>Changes the control of a field on the renderer's dispatcher.</summary>
    /// <param name="field">The field path.</param>
    /// <param name="value">The new value.</param>
    /// <returns>A task that completes when the event is handled.</returns>
    public async Task ChangeValue(string field, string? value) =>
        await Control(field).ChangeAsync(new ChangeEventArgs { Value = value });

    /// <summary>Requests validation of the form on the renderer's dispatcher, as a submit does.</summary>
    /// <returns>Whether the form is valid.</returns>
    public async Task<bool> Validate() =>
        await Cut.InvokeAsync(async () => await Form.ValidateAsync(Xunit.TestContext.Current.CancellationToken));
}
