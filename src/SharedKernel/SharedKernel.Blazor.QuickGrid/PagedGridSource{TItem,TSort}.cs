// Adapted from ViajantesTurismo. See NOTICE.ViajantesTurismo.txt for the MIT license and attribution.

using Microsoft.AspNetCore.Components.QuickGrid;
using SharedKernel.BuildingBlocks;
using SharedKernel.HttpClients;

namespace SharedKernel.Blazor.QuickGrid;

/// <summary>
/// The server-side paging of a <c>QuickGrid</c> that shows a list from an API: it asks for one page at a time, shows the page that
/// the page already fetched without asking again, keeps the total, and tells the page to render again after a fetch of the grid that changed
/// what the page shows (the total, the error message or the failed or loaded state), which happens outside a render.
/// </summary>
/// <remarks>
/// <para>
/// Pass <see cref="ItemsProvider"/> and <see cref="Pagination"/> to the grid, call <see cref="Prefetch"/> from
/// <c>OnInitializedAsync</c> so the page decides between "loading", "empty" and the grid, and show <see cref="Paginator"/> only while
/// <see cref="HasMultiplePages"/>. The grid is rendered only once <see cref="Total"/> is known, so that page comes from the prefetch.
/// </para>
/// <para>
/// A failed page is shown as <see cref="ErrorMessage"/> from the fixed <see cref="HttpOutcomeMessages"/> that you give; text of the
/// server is never shown. The grid then gets an empty page, and the total is zero, so the page shows the error instead of the grid.
/// An exception of the fetch is handed once to <c>exceptionReported</c> and then shown the same way, as the failure copy of
/// <see cref="HttpOutcomeKind.TransportFailure"/>. Data that the page loads next to a list page, such as summary counts, is kept by the
/// page itself: the fetch delegate stores it when the response arrives. The <c>changed</c> callback follows a fetch only when the total,
/// the error message or the failed or loaded state changed, so data that changes with an unchanged total needs the page's own render request. The render that the callback causes makes the grid ask for the same page again, as it does when the page is server-rendered; the source answers that one request from the fetch that caused the render, so a first view or a bookmarked page reads the backend once. A cancelled fetch, such as a newer click on a column header, throws <see cref="OperationCanceledException"/> to the grid, as it expects.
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
    private readonly Action<Exception> _exceptionReported;
    private (PagedGridRequestKey Key, ListSlice<TItem> Page)? _prefetched;
    private Answer? _answer;

    /// <summary>Initializes the source.</summary>
    /// <param name="fetch">Fetches one page. It must pass the request's token on to the API.</param>
    /// <param name="sortFor">Maps the property name of the column that the grid sorts by, or <see langword="null"/> for none, to the API's sort key.</param>
    /// <param name="defaultSort">The sort key of the first page, and of a grid that has no sorted column.</param>
    /// <param name="pageSize">The number of rows of a page; it is the page size that the API uses.</param>
    /// <param name="failures">The fixed copy for a failed fetch.</param>
    /// <param name="changed">
    /// Renders the page again, for example <c>() =&gt; InvokeAsync(StateHasChanged)</c>. The source calls it after a fetch of the grid only
    /// when <see cref="Total"/>, <see cref="ErrorMessage"/> or the failed or loaded state differ from before that fetch, because a render
    /// request after an unchanged fetch makes the grid fetch the same page again. While the returned task runs, a request of the grid
    /// for the page, order and direction that the fetch just read is answered from that fetch without asking the backend again, because the
    /// grid asks for the same page during the render that this callback causes; the result is discarded when the task ends.
    /// </param>
    /// <param name="exceptionReported">
    /// Receives the exception that the fetch threw, once, for your logging or telemetry. The source then shows the failed state
    /// instead of rethrowing; a cancellation is not reported.
    /// </param>
    /// <exception cref="ArgumentNullException">A delegate or <paramref name="failures"/> is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="pageSize"/> is zero or negative.</exception>
    public PagedGridSource(
        Func<PagedGridRequest<TSort>, ValueTask<HttpOutcome<ListSlice<TItem>>>> fetch,
        Func<string?, TSort> sortFor,
        TSort defaultSort,
        int pageSize,
        HttpOutcomeMessages failures,
        Func<Task> changed,
        Action<Exception> exceptionReported)
    {
        ArgumentNullException.ThrowIfNull(fetch);
        ArgumentNullException.ThrowIfNull(sortFor);
        ArgumentNullException.ThrowIfNull(failures);
        ArgumentNullException.ThrowIfNull(changed);
        ArgumentNullException.ThrowIfNull(exceptionReported);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(pageSize);

        _fetch = fetch;
        _sortFor = sortFor;
        _defaultSort = defaultSort;
        _failures = failures;
        _changed = changed;
        _exceptionReported = exceptionReported;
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
    /// Fetches the page that <see cref="Pagination"/> has selected, the first one unless the page selected another, in the default order,
    /// so the page knows the total before it renders the grid. The first request of the grid for that same page, order and direction is
    /// answered from this result without asking the backend again and without calling <c>changed</c>; the result is then discarded, so
    /// any other request, and any later one, fetches fresh data. A failed prefetch is not kept.
    /// </summary>
    /// <param name="ct">Cancels the fetch.</param>
    /// <returns>A task that completes when the page is fetched or the fetch failed, which <see cref="ErrorMessage"/> then says.</returns>
    public async Task Prefetch(CancellationToken ct)
    {
        _prefetched = null;
        var key = new PagedGridRequestKey(Pagination.CurrentPageIndex + 1, _defaultSort, Descending: false);
        var page = await Fetch(new PagedGridRequest<TSort>(key.PageNumber, key.Sort, key.Descending, ct)).ConfigureAwait(true);
        _prefetched = page is null ? null : (key, page);
    }

    private async ValueTask<GridItemsProviderResult<TItem>> Provide(GridItemsProviderRequest<TItem> request)
    {
        var sort = request.SortByColumn is null ? _defaultSort : _sortFor(request.GetSortByProperties().FirstOrDefault().PropertyName);
        var descending = request.SortByColumn is not null && !request.SortByAscending;
        var pageNumber = (request.StartIndex / PageSize) + 1;
        var key = new PagedGridRequestKey(pageNumber, sort, descending);
        var prefetched = _prefetched;
        _prefetched = null;
        if (prefetched is { } kept && kept.Key == key)
        {
            return GridItemsProviderResult.From([.. kept.Page.Items], kept.Page.Total);
        }

        var answer = _answer;
        if (answer is not null && answer.Key == key && ReferenceEquals(Interlocked.CompareExchange(ref _answer, null, answer), answer))
        {
            return ResultOf(answer.Page);
        }

        var before = (Total, ErrorMessage, Failed: ErrorMessage is not null);
        var page = await Fetch(new PagedGridRequest<TSort>(pageNumber, sort, descending, request.CancellationToken)).ConfigureAwait(true);
        if (before != (Total, ErrorMessage, Failed: ErrorMessage is not null))
        {
            // WHY: The render that follows makes the grid ask for this same page again before it records this result.
            var current = new Answer(key, page);
            _answer = current;
            try
            {
                await _changed().ConfigureAwait(true);
            }
            finally
            {
                Interlocked.CompareExchange(ref _answer, null, current);
            }
        }

        return ResultOf(page);
    }

    private static GridItemsProviderResult<TItem> ResultOf(ListSlice<TItem>? page) => page is null
        ? GridItemsProviderResult.From<TItem>([], 0)
        : GridItemsProviderResult.From([.. page.Items], page.Total);

    private async ValueTask<ListSlice<TItem>?> Fetch(PagedGridRequest<TSort> request)
    {
        ErrorMessage = null;
        HttpOutcome<ListSlice<TItem>> outcome;
        try
        {
            outcome = await _fetch(request).ConfigureAwait(true);
        }
        catch (Exception exception) when (exception.ShouldHandleAsFailure(request.CancellationToken))
        {
            _exceptionReported(exception);
            return Fail(HttpOutcomeKind.TransportFailure);
        }

        request.CancellationToken.ThrowIfCancellationRequested();
        if (outcome is { Kind: HttpOutcomeKind.Succeeded, Value: { } page })
        {
            Total = page.Total;
            return page;
        }

        return Fail(outcome.Kind);
    }

    private readonly record struct PagedGridRequestKey(int PageNumber, TSort Sort, bool Descending);

    private sealed record Answer(PagedGridRequestKey Key, ListSlice<TItem>? Page);

    private ListSlice<TItem>? Fail(HttpOutcomeKind kind)
    {
        ErrorMessage = _failures.For(kind);
        Total = 0;
        return null;
    }
}
