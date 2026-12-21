namespace SharedKernel.Blazor.QuickGrid.Tests.Unit;

/// <summary>Assertions on the requests a paged source sends and the state it shows.</summary>
internal static class PagedGridShouldExtensions
{
    /// <summary>Asserts the page, order and direction of a request.</summary>
    /// <param name="request">The request.</param>
    /// <param name="pageNumber">The expected page.</param>
    /// <param name="sort">The expected order.</param>
    /// <param name="descending">Whether the order is expected to be reversed.</param>
    public static void ShouldAskFor(this PagedGridRequest<RowSort> request, int pageNumber, RowSort sort, bool descending)
    {
        request.PageNumber.ShouldBe(pageNumber);
        request.Sort.ShouldBe(sort);
        request.Descending.ShouldBe(descending);
    }

    /// <summary>Asserts that the source shows an error over an empty total.</summary>
    /// <param name="source">The source.</param>
    /// <param name="message">The expected error.</param>
    public static void ShouldShowFailure(this PagedGridSource<Row, RowSort> source, string message)
    {
        source.ErrorMessage.ShouldBe(message);
        source.Total.ShouldBe(0);
    }
}
