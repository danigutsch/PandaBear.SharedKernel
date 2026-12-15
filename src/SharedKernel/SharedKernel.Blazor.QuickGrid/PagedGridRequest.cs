namespace SharedKernel.Blazor.QuickGrid;

/// <summary>What a <see cref="PagedGridSource{TItem, TSort}"/> asks the server for: one page in one order.</summary>
/// <typeparam name="TSort">The sort key type of the API, such as an enum with one member for each sortable column.</typeparam>
/// <param name="PageNumber">The number of the page, counted from 1.</param>
/// <param name="Sort">The sort key.</param>
/// <param name="Descending">Whether the order is descending.</param>
/// <param name="CancellationToken">Ends when the grid asks for another page or leaves the page.</param>
public readonly record struct PagedGridRequest<TSort>(int PageNumber, TSort Sort, bool Descending, CancellationToken CancellationToken);
