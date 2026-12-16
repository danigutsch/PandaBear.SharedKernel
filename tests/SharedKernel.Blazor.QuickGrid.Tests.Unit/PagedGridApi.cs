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

    /// <summary>Gets or sets the exception that every request throws, or <see langword="null"/> for none.</summary>
    public Exception? Throws { get; set; }

    /// <summary>Gets the exceptions that the source reported.</summary>
    public List<Exception> Reported { get; } = [];

    /// <summary>Gets the summary that the last successful fetch stored next to its page.</summary>
    public int Summary { get; private set; }

    /// <summary>Gets how often the source asked the page to render again.</summary>
    public int Changes { get; private set; }

    /// <summary>Creates a source over this API.</summary>
    /// <returns>The source.</returns>
    public PagedGridSource<Row, RowSort> CreateSource() => CreateSource(() =>
    {
        Changes++;
        return Task.CompletedTask;
    });

    /// <summary>Creates a source over this API whose page is told to render again by <paramref name="changed"/>.</summary>
    /// <param name="changed">Renders the page again.</param>
    /// <returns>The source.</returns>
    public PagedGridSource<Row, RowSort> CreateSource(Func<Task> changed) => new(
        Fetch,
        property => property == nameof(Row.City) ? RowSort.City : RowSort.Name,
        RowSort.Name,
        PageSize,
        new HttpOutcomeMessages("Could not load.").With(HttpOutcomeKind.Forbidden, "Not allowed."),
        changed,
        Reported.Add);

    /// <summary>Gets or sets whether a request completes asynchronously, as an HTTP call does, instead of in the call that started it.</summary>
    public bool Asynchronous { get; set; }

    private async ValueTask<HttpOutcome<ListSlice<Row>>> Fetch(PagedGridRequest<RowSort> request)
    {
        Requests.Add(request);
        if (Asynchronous)
        {
            await Task.Yield();
        }

        if (Throws is not null)
        {
            throw Throws;
        }

        if (Failure != HttpOutcomeKind.Succeeded)
        {
            return HttpOutcomeMapper.Status<ListSlice<Row>>(Failure, HttpStatusCode.InternalServerError);
        }

        var first = (request.PageNumber - 1) * PageSize;
        var rows = Enumerable.Range(first, Math.Min(PageSize, Math.Max(0, Total - first)))
            .Select(index => new Row($"{request.Sort}{request.Descending}{index}", "c" + index))
            .ToList();
        Summary = Total * 10;
        return HttpOutcomeMapper.Succeeded(HttpStatusCode.OK, new ListSlice<Row>(rows, Total));
    }
}
