using System.Linq.Expressions;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;

namespace SharedKernel.Blazor.Tests.Browser;

/// <summary>
/// An edit page as an application writes one: a reorderable picker of photos, the first <see cref="Chosen"/> images of the library, and
/// a single picker of a cover, image 1. It persists only the options of the first chosen page, which it reads once while prerendering.
/// Below them are a country selector and an option picker.
/// </summary>
internal sealed class PickerPage : ComponentBase
{
    private IReadOnlyList<int> _photos = [];
    private int? _cover = 1;
    private string _country = string.Empty;
    private int? _customer;
    private PickerCatalog<int, PickerImage> _catalog = default!;

    /// <summary>Gets or sets the library.</summary>
    [Inject]
    public PickerLibrary Library { get; set; } = default!;

    /// <summary>Gets or sets how many of the first images of the library are chosen as photos.</summary>
    [Parameter]
    public int Chosen { get; set; }

    /// <summary>Gets or sets the options persisted from the prerender to the interactive render: those of the first chosen page.</summary>
    [PersistentState]
    public List<PickerImage>? Known { get; set; }

    /// <inheritdoc />
    protected override async Task OnInitializedAsync()
    {
        _photos = [.. Enumerable.Range(1, Chosen)];
        Known ??= [.. await Library.Lookup(ImagePicker.FirstChosenPage(_photos.Append(1)), CancellationToken.None)];
        _catalog = new PickerCatalog<int, PickerImage>(image => image.Id, Known);
    }

    /// <inheritdoc />
    protected override void BuildRenderTree(RenderTreeBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.OpenComponent<InteractiveMarker>(0);
        builder.CloseComponent();
        builder.OpenComponent<ImagePicker<int, PickerImage>>(1);
        AddLibrary(builder, "photos", "Photos");
        builder.AddComponentParameter(10, nameof(ImagePicker<int, PickerImage>.Values), _photos);
        builder.AddComponentParameter(
            11,
            nameof(ImagePicker<int, PickerImage>.ValuesChanged),
            EventCallback.Factory.Create<IReadOnlyList<int>>(this, photos => _photos = photos));
        builder.AddComponentParameter(12, nameof(ImagePicker<int, PickerImage>.Reorderable), true);
        builder.CloseComponent();
        builder.OpenComponent<ImagePicker<int, PickerImage>>(13);
        AddLibrary(builder, "cover", "Cover");
        builder.AddComponentParameter(20, nameof(ImagePicker<int, PickerImage>.Value), _cover);
        builder.AddComponentParameter(21, nameof(ImagePicker<int, PickerImage>.ValueChanged), EventCallback.Factory.Create<int?>(this, cover => _cover = cover));
        builder.CloseComponent();
        builder.OpenComponent<CountrySelector>(22);
        builder.AddComponentParameter(23, nameof(CountrySelector.Id), "country");
        builder.AddComponentParameter(24, nameof(CountrySelector.Value), _country);
        builder.AddComponentParameter(25, nameof(CountrySelector.ValueChanged), EventCallback.Factory.Create<string>(this, country => _country = country));
        builder.AddComponentParameter(26, nameof(CountrySelector.ValueExpression), (Expression<Func<string>>)(() => _country));
        builder.CloseComponent();
        builder.OpenComponent<OptionPicker<int, PickerOption>>(27);
        AddCustomers(builder);
        builder.CloseComponent();
        builder.OpenElement(40, "output");
        builder.AddAttribute(41, "id", "chosen-customer");
        builder.AddContent(42, _customer);
        builder.CloseElement();
    }

    private void AddCustomers(RenderTreeBuilder builder)
    {
        builder.AddComponentParameter(28, nameof(OptionPicker<int, PickerOption>.Load), (Func<string, int, CancellationToken, Task<ListSlice<PickerOption>>>)SearchCustomers);
        builder.AddComponentParameter(29, nameof(OptionPicker<int, PickerOption>.KeyOf), (Func<PickerOption, int>)(option => option.Id));
        builder.AddComponentParameter(30, nameof(OptionPicker<int, PickerOption>.LabelOf), (Func<PickerOption, string>)(option => option.Name));
        builder.AddComponentParameter(31, nameof(OptionPicker<int, PickerOption>.FieldId), "customer");
        builder.AddComponentParameter(32, nameof(OptionPicker<int, PickerOption>.SearchId), "customer-search");
        builder.AddComponentParameter(33, nameof(OptionPicker<int, PickerOption>.FieldLabel), "Customer");
        builder.AddComponentParameter(34, nameof(OptionPicker<int, PickerOption>.SearchLabel), "Search customers");
        builder.AddComponentParameter(35, nameof(OptionPicker<int, PickerOption>.EmptyLabel), "-- Select Customer --");
        builder.AddComponentParameter(36, nameof(OptionPicker<int, PickerOption>.OperationName), "Test.LoadCustomers");
        builder.AddComponentParameter(37, nameof(OptionPicker<int, PickerOption>.Value), _customer);
        builder.AddComponentParameter(38, nameof(OptionPicker<int, PickerOption>.ValueChanged), EventCallback.Factory.Create<int?>(this, customer => _customer = customer));
        builder.AddComponentParameter(39, nameof(OptionPicker<int, PickerOption>.ValueExpression), (Expression<Func<int?>>)(() => _customer));
    }

    private static Task<ListSlice<PickerOption>> SearchCustomers(string query, int limit, CancellationToken ct)
    {
        var matches = OptionPickerRendering.Catalog.Where(option => option.Name.Contains(query, StringComparison.OrdinalIgnoreCase)).ToList();
        return Task.FromResult(new ListSlice<PickerOption>([.. matches.Take(limit)], matches.Count));
    }

    private void AddLibrary(RenderTreeBuilder builder, string id, string label)
    {
        builder.AddComponentParameter(2, nameof(ImagePicker<int, PickerImage>.Id), id);
        builder.AddComponentParameter(3, nameof(ImagePicker<int, PickerImage>.Label), label);
        builder.AddComponentParameter(4, nameof(ImagePicker<int, PickerImage>.Search), (Func<string, int, CancellationToken, Task<ListSlice<PickerImage>>>)Library.Search);
        builder.AddComponentParameter(5, nameof(ImagePicker<int, PickerImage>.Lookup), (Func<IReadOnlyList<int>, CancellationToken, Task<IReadOnlyList<PickerImage>>>)Library.Lookup);
        builder.AddComponentParameter(6, nameof(ImagePicker<int, PickerImage>.Catalog), _catalog);
        builder.AddComponentParameter(7, nameof(ImagePicker<int, PickerImage>.LabelOf), (Func<PickerImage, string>)(image => image.Label));
        builder.AddComponentParameter(8, nameof(ImagePicker<int, PickerImage>.ThumbnailOf), (Func<PickerImage, string?>)(image => image.Thumbnail));
        builder.AddComponentParameter(9, nameof(ImagePicker<int, PickerImage>.Debounce), TimeSpan.Zero);
    }
}
