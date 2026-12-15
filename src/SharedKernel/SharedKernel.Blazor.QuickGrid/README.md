# PandaBear.SharedKernel.Blazor.QuickGrid

[![Repository-wide build status](https://github.com/danigutsch/PandaBear.SharedKernel/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/danigutsch/PandaBear.SharedKernel/actions/workflows/ci.yml)

Packages remain preview (prerelease); stable packages, tags, and releases require separate authorization.

Server-side paging for the ASP.NET Core `QuickGrid`. It is a separate package so that `PandaBear.SharedKernel.Blazor` does not depend on
`Microsoft.AspNetCore.Components.QuickGrid`.

## What it does

A list page that shows a table from an API repeats the same code: map the sorted column to the API's sort key, turn the grid's start
index into a page number, ask for one page, keep the total so the page can show "loading", "empty" or the grid, show the first page that
the page already fetched without fetching it twice, tell the page to render again when a fetch changed the total, and show a fixed
message when the fetch fails. `PagedGridSource<TItem, TSort>` does that once:

```razor
<QuickGrid TGridItem="GetTourListItemDto" ItemsProvider="@_source.ItemsProvider" Pagination="@_source.Pagination" Class="table">
    <PropertyColumn Property="@(tour => tour.Name)" Title="Name" Sortable="true" />
</QuickGrid>
@if (_source.HasMultiplePages)
{
    <Paginator State="@_source.Pagination" />
}
```

```csharp
protected override async Task OnInitializedAsync()
{
    _source = new PagedGridSource<GetTourListItemDto, TourPageSort>(
        async request => (await Tours.GetTourPage(request.PageNumber, request.Sort, request.Descending, request.CancellationToken))
            .Select(page => new ListSlice<GetTourListItemDto>(page.Items, page.Total)),
        property => property switch { nameof(GetTourListItemDto.StartDate) => TourPageSort.StartDate, _ => TourPageSort.Name },
        defaultSort: TourPageSort.Name,
        pageSize: ContractConstants.TourListPageSize,
        new HttpOutcomeMessages("Tours could not be loaded. Try again later."),
        changed: () => InvokeAsync(StateHasChanged));
    await _source.Prefetch(CancellationToken.None);
}
```

- `Prefetch` fetches the first page in the default order. The page renders the grid only once `Total` is known; the grid then shows
  that page without a second request, once. A different page or order is fetched.
- The page number is `StartIndex / PageSize + 1`; the order is descending when a column is sorted and not ascending.
- `Total`, `ErrorMessage` and `HasMultiplePages` drive the page. A failed fetch gives the grid an empty page and a total of zero, and
  `ErrorMessage` holds the copy of your `HttpOutcomeMessages` for the failure kind. Text of the server is never shown.
- When a fetch changes the total or the error, which happens outside a render, the source calls the `changed` callback you gave.
- A canceled fetch (the user clicked another column header) is passed on as `OperationCanceledException`, which the grid expects.

`HttpOutcome<T>.Select` in `PandaBear.SharedKernel.HttpClients` converts an API's page contract to the `ListSlice<T>` that the source
reads, and keeps the failure kind.

## Dependencies

`Microsoft.AspNetCore.Components.QuickGrid` (Microsoft, version from `Directory.Packages.props`), `PandaBear.SharedKernel.Blazor` and
`PandaBear.SharedKernel.HttpClients`. Package ID: `PandaBear.SharedKernel.Blazor.QuickGrid`. C# namespace: `SharedKernel.Blazor.QuickGrid`.
