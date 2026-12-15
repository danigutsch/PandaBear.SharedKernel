using Microsoft.AspNetCore.Components.QuickGrid;
using SharedKernel.Testing;

namespace SharedKernel.Blazor.QuickGrid.Tests.Unit;

/// <summary>Tests the server-side paging of a QuickGrid.</summary>
[Trait(TestTraitNames.ScopeName, "unit")]
public sealed class PagedGridSourceTests : BunitContext
{
    private readonly PagedGridApi _api = new();

    /// <summary>Lets the grid load its script module.</summary>
    public PagedGridSourceTests() => JSInterop.Mode = JSRuntimeMode.Loose;

    [Fact]
    public async Task Prefetch_learns_the_total_and_the_grid_shows_that_page_without_asking_again()
    {
        // Arrange
        var source = _api.CreateSource();
        await source.Prefetch(Xunit.TestContext.Current.CancellationToken);

        // Act
        var cut = Render<GridHost>(parameters => parameters.Add(host => host.Source, source));
        cut.WaitForState(() => cut.FindAll("tbody tr").Count == PagedGridApi.PageSize);

        // Assert
        source.Total.ShouldBe(5);
        source.HasMultiplePages.ShouldBeTrue();
        source.ErrorMessage.ShouldBeNull();
        _api.Requests.Count.ShouldBe(1);
        _api.Requests[0].PageNumber.ShouldBe(1);
        cut.FindAll("tbody td")[0].TextContent.ShouldBe("NameFalse0");
    }

    [Fact]
    public async Task Another_page_is_fetched_by_its_number()
    {
        // Arrange
        var source = _api.CreateSource();
        await source.Prefetch(Xunit.TestContext.Current.CancellationToken);
        var cut = Render<GridHost>(parameters => parameters.Add(host => host.Source, source));
        cut.WaitForState(() => cut.FindAll("tbody tr").Count == PagedGridApi.PageSize);

        // Act
        await cut.InvokeAsync(() => source.Pagination.SetCurrentPageIndexAsync(1));
        cut.WaitForState(() => _api.Requests.Count == 2);

        // Assert
        _api.Requests[1].PageNumber.ShouldBe(2);
        _api.Requests[1].Sort.ShouldBe(RowSort.Name);
        _api.Requests[1].Descending.ShouldBeFalse();
    }

    [Fact]
    public async Task Sorting_by_a_column_asks_for_its_key_and_the_first_page_again()
    {
        // Arrange
        var source = _api.CreateSource();
        await source.Prefetch(Xunit.TestContext.Current.CancellationToken);
        var cut = Render<GridHost>(parameters => parameters.Add(host => host.Source, source));
        cut.WaitForState(() => cut.FindAll("tbody tr").Count == PagedGridApi.PageSize);

        var grid = cut.FindComponent<QuickGrid<Row>>().Instance;
        var city = cut.FindComponents<PropertyColumn<Row, string>>()[1].Instance;

        // Act
        await cut.InvokeAsync(() => grid.SortByColumnAsync(city, SortDirection.Ascending));
        cut.WaitForState(() => _api.Requests.Count == 2);
        await cut.InvokeAsync(() => grid.SortByColumnAsync(city, SortDirection.Descending));
        cut.WaitForState(() => _api.Requests.Count == 3);

        // Assert
        _api.Requests[1].PageNumber.ShouldBe(1);
        _api.Requests[1].Sort.ShouldBe(RowSort.City);
        _api.Requests[1].Descending.ShouldBeFalse();
        _api.Requests[2].Sort.ShouldBe(RowSort.City);
        _api.Requests[2].Descending.ShouldBeTrue();
    }

    [Fact]
    public async Task A_fetch_that_changes_the_total_asks_the_page_to_render_again()
    {
        // Arrange
        var source = _api.CreateSource();
        await source.Prefetch(Xunit.TestContext.Current.CancellationToken);
        var cut = Render<GridHost>(parameters => parameters.Add(host => host.Source, source));
        cut.WaitForState(() => cut.FindAll("tbody tr").Count == PagedGridApi.PageSize);
        _api.Total = 3;

        // Act
        await cut.InvokeAsync(() => source.Pagination.SetCurrentPageIndexAsync(1));
        cut.WaitForState(() => _api.Changes > 0);

        // Assert
        source.Total.ShouldBe(3);
        _api.Changes.ShouldBe(1);
    }

    [Fact]
    public async Task A_failed_fetch_shows_the_fixed_copy_of_its_kind_and_an_empty_total()
    {
        // Arrange
        _api.Failure = HttpOutcomeKind.Forbidden;
        var source = _api.CreateSource();

        // Act
        await source.Prefetch(Xunit.TestContext.Current.CancellationToken);

        // Assert
        source.ErrorMessage.ShouldBe("Not allowed.");
        source.Total.ShouldBe(0);
        source.HasMultiplePages.ShouldBeFalse();
    }

    [Fact]
    public async Task A_failure_without_its_own_copy_uses_the_fallback()
    {
        // Arrange
        _api.Failure = HttpOutcomeKind.TransportFailure;
        var source = _api.CreateSource();

        // Act
        await source.Prefetch(Xunit.TestContext.Current.CancellationToken);

        // Assert
        source.ErrorMessage.ShouldBe("Could not load.");
    }

    [Fact]
    public async Task A_canceled_prefetch_throws_and_keeps_no_total()
    {
        // Arrange
        var source = _api.CreateSource();
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();

        // Act
        var prefetch = async () => await source.Prefetch(cancellation.Token);

        // Assert
        await prefetch.ShouldThrowAssignableTo<OperationCanceledException>();
        source.Total.ShouldBeNull();
    }

    [Fact]
    public void The_source_refuses_missing_parts_and_an_empty_page_size()
    {
        // Arrange
        var messages = new HttpOutcomeMessages("x");

        // Act
        Func<object?> noFetch = () => new PagedGridSource<Row, RowSort>(null!, static _ => RowSort.Name, RowSort.Name, 1, messages, static () => Task.CompletedTask);
        Func<object?> noSort = () => new PagedGridSource<Row, RowSort>(static _ => throw new InvalidOperationException(), null!, RowSort.Name, 1, messages, static () => Task.CompletedTask);
        Func<object?> noMessages = () => new PagedGridSource<Row, RowSort>(static _ => throw new InvalidOperationException(), static _ => RowSort.Name, RowSort.Name, 1, null!, static () => Task.CompletedTask);
        Func<object?> noChange = () => new PagedGridSource<Row, RowSort>(static _ => throw new InvalidOperationException(), static _ => RowSort.Name, RowSort.Name, 1, messages, null!);
        Func<object?> noPage = () => new PagedGridSource<Row, RowSort>(static _ => throw new InvalidOperationException(), static _ => RowSort.Name, RowSort.Name, 0, messages, static () => Task.CompletedTask);

        // Assert
        noFetch.ShouldThrow<ArgumentNullException>();
        noSort.ShouldThrow<ArgumentNullException>();
        noMessages.ShouldThrow<ArgumentNullException>();
        noChange.ShouldThrow<ArgumentNullException>();
        noPage.ShouldThrow<ArgumentOutOfRangeException>();
    }
}
