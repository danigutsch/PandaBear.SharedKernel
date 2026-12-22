using Microsoft.AspNetCore.Components.QuickGrid;

namespace SharedKernel.Blazor.QuickGrid.Tests.Unit;

/// <summary>A grid over a paged source that has shown its first rows.</summary>
internal sealed class RenderedGrid
{
    private RenderedGrid(BunitContext context, PagedGridSource<Row, RowSort> source)
    {
        Source = source;
        Cut = context.Render<GridHost>(parameters => parameters.Add(host => host.Source, source));
        Cut.WaitForState(() => Cut.FindAll("tbody tr").Count == PagedGridApi.PageSize);
    }

    /// <summary>Gets the source of the grid.</summary>
    public PagedGridSource<Row, RowSort> Source { get; }

    /// <summary>Gets the rendered host.</summary>
    public IRenderedComponent<GridHost> Cut { get; }

    /// <summary>Gets the grid.</summary>
    public QuickGrid<Row> Grid => Cut.FindComponent<QuickGrid<Row>>().Instance;

    /// <summary>Gets the sortable name column.</summary>
    public PropertyColumn<Row, string> NameColumn => Cut.FindComponents<PropertyColumn<Row, string>>()[0].Instance;

    /// <summary>Gets the sortable city column.</summary>
    public PropertyColumn<Row, string> CityColumn => Cut.FindComponents<PropertyColumn<Row, string>>()[1].Instance;

    /// <summary>Renders a grid over a source and waits for a full page of rows.</summary>
    /// <param name="context">The test context.</param>
    /// <param name="source">The source.</param>
    /// <returns>The rendered grid.</returns>
    public static RenderedGrid Over(BunitContext context, PagedGridSource<Row, RowSort> source) => new(context, source);

    /// <summary>Prefetches the first page of the API's source, as a prerendering page does, and renders its grid.</summary>
    /// <param name="context">The test context.</param>
    /// <param name="api">The API.</param>
    /// <returns>The rendered grid.</returns>
    public static async Task<RenderedGrid> Prefetched(BunitContext context, PagedGridApi api)
    {
        var source = api.CreateSource();
        await source.Prefetch(Xunit.TestContext.Current.CancellationToken);
        return new RenderedGrid(context, source);
    }
}
