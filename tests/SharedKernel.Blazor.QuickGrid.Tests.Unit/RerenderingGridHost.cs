using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.QuickGrid;
using Microsoft.AspNetCore.Components.Rendering;

namespace SharedKernel.Blazor.QuickGrid.Tests.Unit;

/// <summary>
/// Is a list page as an application writes it: it creates the source in <c>OnInitialized</c> with a <c>changed</c> callback that renders the
/// page again, selects a bookmarked page before the grid's first request, and does not call <c>Prefetch</c>.
/// </summary>
internal sealed class RerenderingGridHost : ComponentBase
{
    private PagedGridSource<Row, RowSort> _source = default!;

    /// <summary>Gets or sets the API that the source reads.</summary>
    [Parameter]
    public PagedGridApi Api { get; set; } = default!;

    /// <summary>Gets or sets the zero-based page index of a bookmarked page.</summary>
    [Parameter]
    public int PageIndex { get; set; }

    /// <summary>Gets how often the page rendered.</summary>
    public int Renders { get; private set; }

    /// <inheritdoc />
    protected override void OnInitialized() => _source = Api.CreateSource(async () => await InvokeAsync(StateHasChanged));

    /// <inheritdoc />
    protected override async Task OnParametersSetAsync()
    {
        if (PageIndex > 0)
        {
            await _source.Pagination.SetCurrentPageIndexAsync(PageIndex);
        }
    }

    /// <inheritdoc />
    protected override void BuildRenderTree(RenderTreeBuilder builder)
    {
        Renders++;
        builder.OpenComponent<QuickGrid<Row>>(0);
        builder.AddAttribute(1, nameof(QuickGrid<Row>.ItemsProvider), _source.ItemsProvider);
        builder.AddAttribute(2, nameof(QuickGrid<Row>.Pagination), _source.Pagination);
        builder.AddAttribute(3, nameof(QuickGrid<Row>.ChildContent), (RenderFragment)(columns =>
        {
            columns.OpenComponent<PropertyColumn<Row, string>>(0);
            columns.AddAttribute(1, nameof(PropertyColumn<Row, string>.Property), (System.Linq.Expressions.Expression<Func<Row, string>>)(row => row.Name));
            columns.AddAttribute(2, nameof(PropertyColumn<Row, string>.Title), "Name");
            columns.CloseComponent();
        }));
        builder.CloseComponent();
    }
}
