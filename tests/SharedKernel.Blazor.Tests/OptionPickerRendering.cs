namespace SharedKernel.Blazor.Tests;

/// <summary>Renders the option picker with the parameters that every test needs.</summary>
internal static class OptionPickerRendering
{
    /// <summary>The catalog that the tests search.</summary>
    public static readonly IReadOnlyList<PickerOption> Catalog =
    [
        new(1, "Alice Adams"),
        new(2, "Bob Brown"),
        new(3, "Alicia Keys"),
    ];

    /// <summary>Renders a picker over <see cref="Catalog"/> that can also be given more parameters.</summary>
    /// <param name="context">The test context.</param>
    /// <param name="load">The search, or null for one over the catalog.</param>
    /// <param name="value">The chosen key, or null.</param>
    /// <param name="onValueChanged">Observes the chosen key, or null.</param>
    /// <param name="configure">Adds parameters.</param>
    /// <returns>The rendered picker.</returns>
    public static IRenderedComponent<OptionPicker<int, PickerOption>> RenderPicker(
        this BunitContext context,
        Func<string, int, CancellationToken, Task<ListSlice<PickerOption>>>? load = null,
        int? value = null,
        Action<int?>? onValueChanged = null,
        Action<ComponentParameterCollectionBuilder<OptionPicker<int, PickerOption>>>? configure = null) =>
        context.Render<OptionPicker<int, PickerOption>>(parameters =>
        {
            var model = new PickerFormModel { Choice = value };
            parameters
                .Add(component => component.Load, load ?? Search)
                .Add(component => component.KeyOf, static option => option.Id)
                .Add(component => component.LabelOf, static option => option.Name)
                .Add(component => component.FieldId, "customer")
                .Add(component => component.SearchId, "customer-search")
                .Add(component => component.FieldLabel, "Customer")
                .Add(component => component.SearchLabel, "Search customers")
                .Add(component => component.EmptyLabel, "-- Select Customer --")
                .Add(component => component.OperationName, "Test.LoadCustomers")
                .Add(component => component.Value, value)
                .Add(component => component.ValueExpression, () => model.Choice)
                .Add(component => component.ValueChanged, key =>
                {
                    model.Choice = key;
                    onValueChanged?.Invoke(key);
                });
            configure?.Invoke(parameters);
        });

    /// <summary>Creates a search that fails with the given exception.</summary>
    /// <param name="failure">The exception to throw.</param>
    /// <returns>The search.</returns>
    public static Func<string, int, CancellationToken, Task<ListSlice<PickerOption>>> Failing(Exception failure) =>
        (_, _, _) => throw failure;

    /// <summary>Creates a search that always finds the given options.</summary>
    /// <param name="options">The options to find.</param>
    /// <returns>The search.</returns>
    public static Func<string, int, CancellationToken, Task<ListSlice<PickerOption>>> Finding(params PickerOption[] options) =>
        (_, _, _) => Task.FromResult(new ListSlice<PickerOption>(options, options.Length));

    /// <summary>Creates a search that counts how often it runs.</summary>
    /// <param name="calls">The counter.</param>
    /// <returns>The search.</returns>
    public static Func<string, int, CancellationToken, Task<ListSlice<PickerOption>>> Counting(List<string> calls) =>
        (query, _, _) =>
        {
            calls.Add(query);
            return Task.FromResult(new ListSlice<PickerOption>([], 0));
        };

    private static Task<ListSlice<PickerOption>> Search(string query, int limit, CancellationToken ct)
    {
        var matches = Catalog.Where(option => option.Name.Contains(query, StringComparison.OrdinalIgnoreCase)).ToList();
        return Task.FromResult(new ListSlice<PickerOption>([.. matches.Take(limit)], matches.Count));
    }
}
