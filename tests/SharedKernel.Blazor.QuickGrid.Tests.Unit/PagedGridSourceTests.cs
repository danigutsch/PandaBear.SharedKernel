using Microsoft.AspNetCore.Components.QuickGrid;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.JSInterop;
using SharedKernel.Testing;

namespace SharedKernel.Blazor.QuickGrid.Tests.Unit;

/// <summary>Tests the server-side paging of a QuickGrid.</summary>
[Trait(TestTraitNames.ScopeName, "unit")]
public sealed class PagedGridSourceTests : BunitContext
{
    private readonly PagedGridApi _api = new();

    /// <summary>Lets the grid load its script module.</summary>
    public PagedGridSourceTests() => JSInterop.Mode = JSRuntimeMode.Loose;

    [Theory]
    [InlineData(0, 1)]
    [InlineData(1, 2)]
    public async Task A_server_rendered_page_that_renders_again_when_the_total_changes_reads_the_backend_once(int pageIndex, int pageNumber)
    {
        // Arrange
        _api.Asynchronous = true;
        await using var services = new ServiceCollection().AddLogging().AddSingleton<IJSRuntime, UnusedJsRuntime>().AddSingleton<NavigationManager, FixedNavigationManager>().BuildServiceProvider();
        await using var renderer = new HtmlRenderer(services, services.GetRequiredService<ILoggerFactory>());

        // Act
        var html = await renderer.Dispatcher.InvokeAsync(async () =>
        {
            var output = await renderer.RenderComponentAsync<RerenderingGridHost>(ParameterView.FromDictionary(
                new Dictionary<string, object?> { [nameof(RerenderingGridHost.Api)] = _api, [nameof(RerenderingGridHost.PageIndex)] = pageIndex }));
            return output.ToHtmlString();
        });

        // Assert
        _api.Requests.Count.ShouldBe(1);
        _api.Requests[0].PageNumber.ShouldBe(pageNumber);
        html.ShouldContain("NameFalse", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_later_request_after_the_rerender_reads_the_backend_again()
    {
        // Arrange
        var cut = Render<RerenderingGridHost>(parameters => parameters.Add(host => host.Api, _api));
        cut.WaitForState(() => cut.FindAll("tbody tr").Count > 0);
        var grid = cut.FindComponent<QuickGrid<Row>>().Instance;

        // Act
        await cut.InvokeAsync(async () => await grid.RefreshDataAsync());
        cut.WaitForState(() => _api.Requests.Count == 2);

        // Assert
        _api.Requests.Count.ShouldBe(2);
        _api.Requests[1].PageNumber.ShouldBe(1);
    }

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
    public async Task A_second_request_for_the_prefetched_page_reads_the_backend_again()
    {
        // Arrange
        var source = _api.CreateSource();
        await source.Prefetch(Xunit.TestContext.Current.CancellationToken);
        var cut = Render<GridHost>(parameters => parameters.Add(host => host.Source, source));
        cut.WaitForState(() => cut.FindAll("tbody tr").Count == PagedGridApi.PageSize);
        var grid = cut.FindComponent<QuickGrid<Row>>().Instance;

        // Act
        await cut.InvokeAsync(async () => await grid.RefreshDataAsync());
        cut.WaitForState(() => _api.Requests.Count == 2);

        // Assert
        _api.Requests.Count.ShouldBe(2);
        _api.Requests[1].PageNumber.ShouldBe(1);
        _api.Requests[1].Sort.ShouldBe(RowSort.Name);
    }

    [Fact]
    public async Task A_request_for_another_page_after_the_prefetch_reads_the_backend()
    {
        // Arrange
        var source = _api.CreateSource();
        await source.Prefetch(Xunit.TestContext.Current.CancellationToken);
        await source.Pagination.SetCurrentPageIndexAsync(1);

        // Act
        var cut = Render<GridHost>(parameters => parameters.Add(host => host.Source, source));
        cut.WaitForState(() => cut.FindAll("tbody tr").Count == PagedGridApi.PageSize);

        // Assert
        _api.Requests.Count.ShouldBe(2);
        _api.Requests[1].PageNumber.ShouldBe(2);
    }

    [Fact]
    public async Task A_request_in_another_order_after_the_prefetch_reads_the_backend()
    {
        // Arrange
        var source = _api.CreateSource();
        await source.Prefetch(Xunit.TestContext.Current.CancellationToken);
        var cut = Render<GridHost>(parameters => parameters.Add(host => host.Source, source));
        cut.WaitForState(() => cut.FindAll("tbody tr").Count == PagedGridApi.PageSize);
        var grid = cut.FindComponent<QuickGrid<Row>>().Instance;
        var name = cut.FindComponents<PropertyColumn<Row, string>>()[0].Instance;

        // Act
        await cut.InvokeAsync(async () => await grid.SortByColumnAsync(name, SortDirection.Descending));
        cut.WaitForState(() => _api.Requests.Count == 2);

        // Assert
        _api.Requests[1].Descending.ShouldBeTrue();
    }

    [Fact]
    public async Task A_failed_prefetch_does_not_suppress_the_next_read()
    {
        // Arrange
        var source = _api.CreateSource();
        _api.Failure = HttpOutcomeKind.Forbidden;
        await source.Prefetch(Xunit.TestContext.Current.CancellationToken);
        _api.Failure = HttpOutcomeKind.Succeeded;

        // Act
        var cut = Render<GridHost>(parameters => parameters.Add(host => host.Source, source));
        cut.WaitForState(() => _api.Requests.Count == 2);

        // Assert
        _api.Requests.Count.ShouldBe(2);
    }

    [Fact]
    public async Task Prefetch_reads_the_page_that_the_pagination_already_selected_and_the_grid_reuses_it()
    {
        // Arrange
        var source = _api.CreateSource();
        await source.Pagination.SetCurrentPageIndexAsync(1);
        await source.Prefetch(Xunit.TestContext.Current.CancellationToken);

        // Act
        var cut = Render<GridHost>(parameters => parameters.Add(host => host.Source, source));
        cut.WaitForState(() => cut.FindAll("tbody tr").Count == PagedGridApi.PageSize);

        // Assert
        _api.Requests.Count.ShouldBe(1);
        _api.Requests[0].PageNumber.ShouldBe(2);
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
        await cut.InvokeAsync(async () => await source.Pagination.SetCurrentPageIndexAsync(1));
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
        await cut.InvokeAsync(async () => await grid.SortByColumnAsync(city, SortDirection.Ascending));
        cut.WaitForState(() => _api.Requests.Count == 2);
        await cut.InvokeAsync(async () => await grid.SortByColumnAsync(city, SortDirection.Descending));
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
        await cut.InvokeAsync(async () => await source.Pagination.SetCurrentPageIndexAsync(1));
        cut.WaitForState(() => _api.Changes > 0);

        // Assert
        source.Total.ShouldBe(3);
        _api.Changes.ShouldBe(1);
    }

    [Fact]
    public async Task A_refetch_that_leaves_the_total_and_the_error_as_they_were_does_not_ask_the_page_to_render_again()
    {
        // Arrange
        var source = _api.CreateSource();
        await source.Prefetch(Xunit.TestContext.Current.CancellationToken);
        var cut = Render<GridHost>(parameters => parameters.Add(host => host.Source, source));
        cut.WaitForState(() => cut.FindAll("tbody tr").Count == PagedGridApi.PageSize);

        // Act
        await cut.InvokeAsync(async () => await source.Pagination.SetCurrentPageIndexAsync(1));
        cut.WaitForState(() => _api.Requests.Count == 2);
        await cut.InvokeAsync(async () => await source.Pagination.SetCurrentPageIndexAsync(2));
        cut.WaitForState(() => _api.Requests.Count == 3);

        // Assert
        source.Total.ShouldBe(5);
        _api.Changes.ShouldBe(0);
    }

    [Fact]
    public async Task An_error_that_appears_or_clears_asks_the_page_to_render_again()
    {
        // Arrange
        var source = _api.CreateSource();
        await source.Prefetch(Xunit.TestContext.Current.CancellationToken);
        var cut = Render<GridHost>(parameters => parameters.Add(host => host.Source, source));
        cut.WaitForState(() => cut.FindAll("tbody tr").Count == PagedGridApi.PageSize);
        _api.Failure = HttpOutcomeKind.Forbidden;

        // Act
        await cut.InvokeAsync(async () => await source.Pagination.SetCurrentPageIndexAsync(1));
        cut.WaitForState(() => _api.Changes == 1);
        var appeared = source.ErrorMessage;
        _api.Failure = HttpOutcomeKind.Succeeded;
        await cut.InvokeAsync(async () => await source.Pagination.SetCurrentPageIndexAsync(0));
        cut.WaitForState(() => _api.Changes == 2);

        // Assert
        appeared.ShouldBe("Not allowed.");
        source.ErrorMessage.ShouldBeNull();
        source.Total.ShouldBe(5);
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
    public async Task An_exception_of_the_fetch_is_reported_once_and_shown_as_a_failed_state()
    {
        // Arrange
        var failure = new InvalidOperationException("boom");
        _api.Throws = failure;
        var source = _api.CreateSource();

        // Act
        await source.Prefetch(Xunit.TestContext.Current.CancellationToken);

        // Assert
        _api.Reported.ShouldBe([failure]);
        source.ErrorMessage.ShouldBe("Could not load.");
        source.Total.ShouldBe(0);
    }

    [Fact]
    public async Task An_exception_of_a_later_page_gives_the_grid_an_empty_page_and_asks_the_page_to_render_again()
    {
        // Arrange
        var source = _api.CreateSource();
        await source.Prefetch(Xunit.TestContext.Current.CancellationToken);
        var cut = Render<GridHost>(parameters => parameters.Add(host => host.Source, source));
        cut.WaitForState(() => cut.FindAll("tbody tr").Count == PagedGridApi.PageSize);
        _api.Throws = new InvalidOperationException("boom");

        // Act
        await cut.InvokeAsync(async () => await source.Pagination.SetCurrentPageIndexAsync(1));
        cut.WaitForState(() => _api.Reported.Count > 0);

        // Assert
        source.ErrorMessage.ShouldBe("Could not load.");
        source.Total.ShouldBe(0);
        _api.Changes.ShouldBeInRange(1, 2);
    }

    [Fact]
    public async Task A_canceled_fetch_is_not_reported_as_a_failure()
    {
        // Arrange
        _api.Throws = new OperationCanceledException();
        var source = _api.CreateSource();
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();

        // Act
        var prefetch = async () => await source.Prefetch(cancellation.Token);

        // Assert
        await prefetch.ShouldThrowAssignableTo<OperationCanceledException>();
        _api.Reported.ShouldBeEmpty();
    }

    [Fact]
    public async Task Data_that_a_later_fetch_stores_next_to_its_page_reaches_the_page_through_the_render_request()
    {
        // Arrange
        var source = _api.CreateSource();
        await source.Prefetch(Xunit.TestContext.Current.CancellationToken);
        var cut = Render<GridHost>(parameters => parameters.Add(host => host.Source, source));
        cut.WaitForState(() => cut.FindAll("tbody tr").Count == PagedGridApi.PageSize);
        _api.Total = 4;

        // Act
        await cut.InvokeAsync(async () => await source.Pagination.SetCurrentPageIndexAsync(1));
        cut.WaitForState(() => _api.Changes > 0);

        // Assert
        _api.Summary.ShouldBe(40);
        _api.Changes.ShouldBe(1);
    }

    [Fact]
    public void The_source_refuses_missing_parts_and_an_empty_page_size()
    {
        // Arrange
        var messages = new HttpOutcomeMessages("x");

        // Act
        Func<object?> noFetch = () => new PagedGridSource<Row, RowSort>(null!, static _ => RowSort.Name, RowSort.Name, 1, messages, static () => Task.CompletedTask, static _ => { });
        Func<object?> noSort = () => new PagedGridSource<Row, RowSort>(static _ => throw new InvalidOperationException(), null!, RowSort.Name, 1, messages, static () => Task.CompletedTask, static _ => { });
        Func<object?> noMessages = () => new PagedGridSource<Row, RowSort>(static _ => throw new InvalidOperationException(), static _ => RowSort.Name, RowSort.Name, 1, null!, static () => Task.CompletedTask, static _ => { });
        Func<object?> noChange = () => new PagedGridSource<Row, RowSort>(static _ => throw new InvalidOperationException(), static _ => RowSort.Name, RowSort.Name, 1, messages, null!, static _ => { });
        Func<object?> noReport = () => new PagedGridSource<Row, RowSort>(static _ => throw new InvalidOperationException(), static _ => RowSort.Name, RowSort.Name, 1, messages, static () => Task.CompletedTask, null!);
        Func<object?> noPage = () => new PagedGridSource<Row, RowSort>(static _ => throw new InvalidOperationException(), static _ => RowSort.Name, RowSort.Name, 0, messages, static () => Task.CompletedTask, static _ => { });

        // Assert
        noFetch.ShouldThrow<ArgumentNullException>();
        noSort.ShouldThrow<ArgumentNullException>();
        noMessages.ShouldThrow<ArgumentNullException>();
        noChange.ShouldThrow<ArgumentNullException>();
        noReport.ShouldThrow<ArgumentNullException>();
        noPage.ShouldThrow<ArgumentOutOfRangeException>();
    }
}
