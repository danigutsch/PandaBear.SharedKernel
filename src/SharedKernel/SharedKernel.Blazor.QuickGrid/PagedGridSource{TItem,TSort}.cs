// Adapted from ViajantesTurismo. See NOTICE.ViajantesTurismo.txt for the MIT license and attribution.

using Microsoft.AspNetCore.Components.QuickGrid;
using SharedKernel.HttpClients;

namespace SharedKernel.Blazor.QuickGrid;

/// <summary>
/// The server-side paging of a <c>QuickGrid</c> that shows a list from an API: it asks for one page at a time, shows the first page that
/// the page already fetched without asking again, keeps the total, and tells the page to render again when the total or the failure
/// changed during a fetch, which happens outside a render.
/// </summary>
/// <remarks>
/// <para>
/// Pass <see cref="ItemsProvider"/> and <see cref="Pagination"/> to the grid, call <see cref="Prefetch"/> from
/// <c>OnInitializedAsync</c> so the page decides between "loading", "empty" and the grid, and show <see cref="Paginator"/> only while
/// <see cref="HasMultiplePages"/>. The grid is rendered only once <see cref="Total"/> is known, so the first page comes from the prefetch.
/// </para>
/// <para>
/// A failed page is shown as <see cref="ErrorMessage"/> from the fixed <see cref="HttpOutcomeMessages"/> that you give; text of the
/// server is never shown. The grid then gets an empty page, and the total is zero, so the page shows the error instead of the grid.
/// A cancelled fetch, such as a newer click on a column header, throws <see cref="OperationCanceledException"/> to the grid, as it expects.
/// Use it on the renderer's synchronization context.
/// </para>
/// </remarks>
/// <typeparam name="TItem">The row type.</typeparam>
/// <typeparam name="TSort">The sort key type of the API.</typeparam>
public sealed class PagedGridSource<TItem, TSort>
    where TSort : struct, Enum
{
    private readonly Func<PagedGridRequest<TSort>, ValueTask<HttpOutcome<ListSlice<TItem>>>> _fetch;
    private readonly Func<string?, TSort> _sortFor;
    private readonly TSort _defaultSort;
    private readonly HttpOutcomeMessages _failures;
    private readonly Func<Task> _changed;
    private ListSlice<TItem>? _prefetched;

    /// <summary>Initializes the source.</summary>
    /// <param name="fetch">Fetches one page. It must pass the request's token on to the API.</param>
    /// <param name="sortFor">Maps the property name of the column that the grid sorts by, or <see langword="null"/> for none, to the API's sort key.</param>
    /// <param name="defaultSort">The sort key of the first page, and of a grid that has no sorted column.</param>
    /// <param name="pageSize">The number of rows of a page; it is the page size that the API uses.</param>
    /// <param name="failures">The fixed copy for a failed fetch.</param>
    /// <param name="changed">Renders the page again, for example <c>() =&gt; InvokeAsync(StateHasChanged)</c>.</param>
    /// <exception cref="ArgumentNullException">A delegate or <paramref name="failures"/> is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="pageSize"/> is zero or negative.</exception>
    public PagedGridSource(
        Func<PagedGridRequest<TSort>, ValueTask<HttpOutcome<ListSlice<TItem>>>> fetch,
        Func<string?, TSort> sortFor,
        TSort defaultSort,
        int pageSize,
        HttpOutcomeMessages failures,
        Func<Task> changed)
    {
        ArgumentNullException.ThrowIfNull(fetch);
        ArgumentNullException.ThrowIfNull(sortFor);
        ArgumentNullException.ThrowIfNull(failures);
        ArgumentNullException.ThrowIfNull(changed);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(pageSize);

        _fetch = fetch;
        _sortFor = sortFor;
        _defaultSort = defaultSort;
        _failures = failures;
        _changed = changed;
        PageSize = pageSize;
        Pagination = new PaginationState { ItemsPerPage = pageSize };
        ItemsProvider = Provide;
    }

    /// <summary>Gets the number of rows of a page.</summary>
    public int PageSize { get; }

    /// <summary>Gets the pagination state to give the grid and a <c>Paginator</c>.</summary>
    public PaginationState Pagination { get; }

    /// <summary>Gets the provider to give the grid as its <c>ItemsProvider</c>.</summary>
    public GridItemsProvider<TItem> ItemsProvider { get; }

    /// <summary>Gets the number of rows in all pages, or <see langword="null"/> until the first fetch finished.</summary>
    public int? Total { get; private set; }

    /// <summary>Gets the fixed failure copy of the last fetch, or <see langword="null"/> when it succeeded.</summary>
    public string? ErrorMessage { get; private set; }

    /// <summary>Gets whether the rows do not fit one page, so the paginator is needed.</summary>
    public bool HasMultiplePages => Total > PageSize;

    /// <summary>
    /// Fetches the first page in the default order, so the page knows the total before it renders the grid. The grid shows that page
    /// without fetching it again, once; a different order or page is fetched.
    /// </summary>
    /// <param name="ct">Cancels the fetch.</param>
    /// <returns>A task that completes when the page is fetched or the fetch failed, which <see cref="ErrorMessage"/> then says.</returns>
    public async Task Prefetch(CancellationToken ct)
    {
        _prefetched = await Fetch(new PagedGridRequest<TSort>(1, _defaultSort, Descending: false, ct)).ConfigureAwait(true);
    }

    private async ValueTask<GridItemsProviderResult<TItem>> Provide(GridItemsProviderRequest<TItem> request)
    {
        var sort = request.SortByColumn is null ? _defaultSort : _sortFor(request.GetSortByProperties().FirstOrDefault().PropertyName);
        var descending = request.SortByColumn is not null && !request.SortByAscending;
        var pageNumber = (request.StartIndex / PageSize) + 1;
        var prefetched = _prefetched;
        _prefetched = null;
        if (prefetched is not null && pageNumber == 1 && EqualityComparer<TSort>.Default.Equals(sort, _defaultSort) && !descending)
        {
            return GridItemsProviderResult.From([.. prefetched.Items], prefetched.Total);
        }

        var previousTotal = Total;
        var previousError = ErrorMessage;
        var page = await Fetch(new PagedGridRequest<TSort>(pageNumber, sort, descending, request.CancellationToken)).ConfigureAwait(true);
        if (Total != previousTotal || ErrorMessage != previousError)
        {
            await _changed().ConfigureAwait(true);
        }

        return page is null
            ? GridItemsProviderResult.From<TItem>([], 0)
            : GridItemsProviderResult.From([.. page.Items], page.Total);
    }

    private async ValueTask<ListSlice<TItem>?> Fetch(PagedGridRequest<TSort> request)
    {
        ErrorMessage = null;
        var outcome = await _fetch(request).ConfigureAwait(true);
        request.CancellationToken.ThrowIfCancellationRequested();
        if (outcome is { Kind: HttpOutcomeKind.Succeeded, Value: { } page })
        {
            Total = page.Total;
            return page;
        }

        ErrorMessage = _failures.For(outcome.Kind);
        Total = 0;
        return null;
    }
}
