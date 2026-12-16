namespace SharedKernel.Blazor.Tests;

/// <summary>Renders the country selector with the parameters that every test needs.</summary>
internal static class CountrySelectorRendering
{
    /// <summary>Renders a selector bound to a model whose country is <paramref name="value"/>.</summary>
    /// <param name="context">The test context.</param>
    /// <param name="value">The chosen code.</param>
    /// <param name="onValueChanged">Observes the chosen code, or null.</param>
    /// <param name="configure">Adds parameters.</param>
    /// <returns>The rendered selector.</returns>
    public static IRenderedComponent<CountrySelector> RenderSelector(
        this BunitContext context,
        string value = "",
        Action<string>? onValueChanged = null,
        Action<ComponentParameterCollectionBuilder<CountrySelector>>? configure = null)
    {
        var model = new PickerFormModel { Country = value };
        return context.Render<CountrySelector>(parameters =>
        {
            parameters
                .Add(component => component.Value, value)
                .Add(component => component.ValueExpression, () => model.Country)
                .Add(component => component.ValueChanged, code =>
                {
                    model.Country = code;
                    onValueChanged?.Invoke(code);
                });
            configure?.Invoke(parameters);
        });
    }
}
