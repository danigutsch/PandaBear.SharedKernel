using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.QuickGrid;
using Microsoft.AspNetCore.Components.Rendering;

namespace SharedKernel.Blazor.QuickGrid.Tests.Unit;

/// <summary>Renders a QuickGrid over a paged source with a sortable name column and a plain value column.</summary>
internal sealed class GridHost : ComponentBase
{
    /// <summary>Gets or sets the source whose provider and pagination the grid uses.</summary>
    [Parameter]
    public PagedGridSource<Row, RowSort> Source { get; set; } = default!;

    /// <inheritdoc />
    protected override void BuildRenderTree(RenderTreeBuilder builder)
    {
        builder.OpenComponent<QuickGrid<Row>>(0);
        builder.AddAttribute(1, nameof(QuickGrid<Row>.ItemsProvider), Source.ItemsProvider);
        builder.AddAttribute(2, nameof(QuickGrid<Row>.Pagination), Source.Pagination);
        builder.AddAttribute(3, nameof(QuickGrid<Row>.ChildContent), (RenderFragment)(columns =>
        {
            columns.OpenComponent<PropertyColumn<Row, string>>(0);
            columns.AddAttribute(1, nameof(PropertyColumn<Row, string>.Property), (System.Linq.Expressions.Expression<Func<Row, string>>)(row => row.Name));
            columns.AddAttribute(2, nameof(PropertyColumn<Row, string>.Title), "Name");
            columns.AddAttribute(3, nameof(PropertyColumn<Row, string>.Sortable), true);
            columns.CloseComponent();
            columns.OpenComponent<PropertyColumn<Row, string>>(4);
            columns.AddAttribute(5, nameof(PropertyColumn<Row, string>.Property), (System.Linq.Expressions.Expression<Func<Row, string>>)(row => row.City));
            columns.AddAttribute(6, nameof(PropertyColumn<Row, string>.Title), "City");
            columns.AddAttribute(7, nameof(PropertyColumn<Row, string>.Sortable), true);
            columns.CloseComponent();
        }));
        builder.CloseComponent();
    }
}
