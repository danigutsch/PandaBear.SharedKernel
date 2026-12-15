using System.Net;

namespace SharedKernel.Blazor.QuickGrid.Tests.Unit;

/// <summary>Is a fake paged API with two rows per page that records its requests and the re-render requests of the page.</summary>
internal sealed class PagedGridApi
{
    /// <summary>The rows that a page holds.</summary>
    public const int PageSize = 2;

    /// <summary>Gets the requests that reached the API, in order.</summary>
    public List<PagedGridRequest<RowSort>> Requests { get; } = [];

    /// <summary>Gets or sets how many rows the API holds.</summary>
    public int Total { get; set; } = 5;

    /// <summary>Gets or sets the kind that every request fails with, or the success kind for none.</summary>
    public HttpOutcomeKind Failure { get; set; } = HttpOutcomeKind.Succeeded;

    /// <summary>Gets how often the source asked the page to render again.</summary>
    public int Changes { get; private set; }

    /// <summary>Creates a source over this API.</summary>
    /// <returns>The source.</returns>
    public PagedGridSource<Row, RowSort> CreateSource() => new(
        Fetch,
        property => property == nameof(Row.City) ? RowSort.City : RowSort.Name,
        RowSort.Name,
        PageSize,
        new HttpOutcomeMessages("Could not load.").With(HttpOutcomeKind.Forbidden, "Not allowed."),
        () =>
        {
            Changes++;
            return Task.CompletedTask;
        });

    private ValueTask<HttpOutcome<ListSlice<Row>>> Fetch(PagedGridRequest<RowSort> request)
    {
        Requests.Add(request);
        if (Failure != HttpOutcomeKind.Succeeded)
        {
            return ValueTask.FromResult(HttpOutcomeMapper.Status<ListSlice<Row>>(Failure, HttpStatusCode.InternalServerError));
        }

        var first = (request.PageNumber - 1) * PageSize;
        var rows = Enumerable.Range(first, Math.Min(PageSize, Math.Max(0, Total - first)))
            .Select(index => new Row($"{request.Sort}{request.Descending}{index}", "c" + index))
            .ToList();
        return ValueTask.FromResult(HttpOutcomeMapper.Succeeded(HttpStatusCode.OK, new ListSlice<Row>(rows, Total)));
    }
}
