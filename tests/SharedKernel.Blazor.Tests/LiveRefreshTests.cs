using System.Text.Json;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;
using SharedKernel.ChangeSignals;

namespace SharedKernel.Blazor.Tests;

/// <summary>Tests the island that refreshes a statically rendered page when its data changed.</summary>
[Testing.TestScope(Testing.TestScope.Unit)]
public sealed class LiveRefreshTests : BunitContext
{
    private const string OrdersChannel = LiveRefreshRendering.DefaultChannel;
    private const string CustomersChannel = "customers";
    private static readonly ChangeTopic Orders = new(OrdersChannel);
    private static readonly ChangeTopic Customers = new(CustomersChannel);
    private static readonly TimeSpan Window = LiveRefreshRendering.Window;
    private static readonly TimeSpan Fallback = LiveRefreshRendering.Fallback;

    private readonly ManualTimeProvider _time = new();
    private readonly RecordingNavigation _navigation = new();
    private readonly RecordingLogger<LiveRefresh> _logger = new();
    private readonly RecordingLogger<ChangeSignalHub> _hubLogger = new();
    private readonly ObservedChangeSignals _signals;
    private readonly RefreshBrowser _browser;

    /// <summary>
    /// Creates the context with a manual clock, an in-memory hub that the services own, a navigation manager that counts refreshes and
    /// the script of the island, which refreshes the page through that navigation manager.
    /// </summary>
    public LiveRefreshTests()
    {
        Services.AddSingleton<ILogger<ChangeSignalHub>>(_hubLogger);
        Services.AddInMemoryChangeSignals([OrdersChannel, CustomersChannel]);
        Services.AddSingleton<TimeProvider>(_time);
        Services.AddSingleton<NavigationManager>(_navigation);
        Services.AddSingleton<ILogger<LiveRefresh>>(_logger);
        _browser = new RefreshBrowser(_navigation);
        Services.AddSingleton(_browser.Runtime);
        Services.AddSingleton<IChangeSignals>(_ => _signals!);
        _signals = new ObservedChangeSignals(Services.GetRequiredService<ChangeSignalHub>());
    }

    [Fact]
    public void Nothing_is_rendered_and_nothing_refreshes_while_the_data_is_current()
    {
        // Act
        var cut = this.Show();

        // Assert
        cut.Markup.ShouldBeEmpty();
        _signals.Subscriptions.ShouldBe(1);
        _navigation.Refreshes.ShouldBe(0);
    }

    [Fact]
    public async Task The_first_signal_refreshes_the_page_at_once_without_a_full_load()
    {
        // Arrange
        this.Show();

        // Act
        _signals.Hub.Publish(Orders);
        await _navigation.WaitForRefreshes(1).Guarded();

        // Assert
        _navigation.Refreshes.ShouldBe(1);
        _navigation.ForcedLoads.ShouldBe(0);
    }

    [Fact]
    public async Task A_signal_with_a_key_refreshes_a_page_that_watches_the_whole_channel()
    {
        // Arrange
        this.Show();

        // Act
        _signals.Hub.Publish(new ChangeTopic(OrdersChannel, "42"));
        await _navigation.WaitForRefreshes(1).Guarded();

        // Assert
        _navigation.Refreshes.ShouldBe(1);
    }

    [Fact]
    public async Task A_window_without_another_signal_ends_without_a_second_refresh()
    {
        // Arrange
        var cut = this.Show();
        _signals.Hub.Publish(Orders);
        await _signals.WaitForHandled(1).Guarded();

        // Act
        _time.Advance(Window);
        await cut.InvokeAsync(() => { });

        // Assert
        _navigation.Refreshes.ShouldBe(1);
        _time.PendingTimers.ShouldBe(1);
    }

    [Fact]
    public async Task Several_signals_inside_a_window_give_exactly_one_more_refresh_at_its_end()
    {
        // Arrange
        var cut = this.Show();
        _signals.Hub.Publish(Orders);
        await _signals.WaitForHandled(1).Guarded();

        // Act
        _signals.Hub.Publish(Orders);
        _signals.Hub.Publish(Orders);
        _signals.Hub.Publish(Orders);
        await _signals.WaitForHandled(4).Guarded();
        var beforeTheEnd = _navigation.Refreshes;
        _time.Advance(Window);
        await _navigation.WaitForRefreshes(2).Guarded();
        _time.Advance(Window);
        await cut.InvokeAsync(() => { });

        // Assert
        beforeTheEnd.ShouldBe(1);
        _navigation.Refreshes.ShouldBe(2);
    }

    [Fact]
    public async Task The_refresh_at_the_end_of_a_window_opens_a_new_window()
    {
        // Arrange
        this.Show();
        _signals.Hub.Publish(Orders);
        _signals.Hub.Publish(Orders);
        await _signals.WaitForHandled(2).Guarded();
        _time.Advance(Window);
        await _navigation.WaitForRefreshes(2).Guarded();

        // Act
        _signals.Hub.Publish(Orders);
        await _signals.WaitForHandled(3).Guarded();
        var insideTheSecondWindow = _navigation.Refreshes;
        _time.Advance(Window);
        await _navigation.WaitForRefreshes(3).Guarded();

        // Assert
        insideTheSecondWindow.ShouldBe(2);
        _navigation.Refreshes.ShouldBe(3);
    }

    [Fact]
    public async Task Without_a_window_every_signal_refreshes()
    {
        // Arrange
        this.Show(coalesce: TimeSpan.Zero);

        // Act
        _signals.Hub.Publish(Orders);
        _signals.Hub.Publish(Orders);
        await _navigation.WaitForRefreshes(2).Guarded();

        // Assert
        _navigation.Refreshes.ShouldBe(2);
        _time.PendingTimers.ShouldBe(1);
    }

    [Fact]
    public async Task A_catch_up_refreshes_the_page()
    {
        // Arrange
        this.Show();

        // Act
        _signals.Hub.PublishCatchUp();
        await _navigation.WaitForRefreshes(1).Guarded();

        // Assert
        _navigation.Refreshes.ShouldBe(1);
    }

    [Fact]
    public async Task A_change_during_the_first_load_refreshes_once()
    {
        // Arrange
        var position = _signals.Hub.Position;
        _signals.Hub.Publish(Orders);

        // Act
        var cut = this.Show(position);
        _time.Advance(Window);
        await cut.InvokeAsync(() => { });

        // Assert
        _navigation.Refreshes.ShouldBe(1);
    }

    [Fact]
    public async Task A_position_that_did_not_move_during_the_first_load_does_not_refresh()
    {
        // Arrange
        _signals.Hub.Publish(Orders);

        // Act
        var cut = this.Show(_signals.Hub.Position);
        await cut.InvokeAsync(() => { });

        // Assert
        _navigation.Refreshes.ShouldBe(0);
    }

    [Fact]
    public async Task Changed_topics_end_the_old_subscription_and_start_a_new_one()
    {
        // Arrange
        var cut = this.Show();

        // Act
        cut.Render(parameters => parameters.Add(island => island.Topics, [Customers]));
        _signals.Hub.Publish(Orders);
        _signals.Hub.Publish(Customers);
        await _signals.WaitForHandled(1).Guarded();
        await _navigation.WaitForRefreshes(1).Guarded();

        // Assert
        _signals.Subscriptions.ShouldBe(2);
        _signals.Ended.ShouldBe(1);
        _signals.Handled.ShouldBe(1);
        _navigation.Refreshes.ShouldBe(1);
    }

    [Fact]
    public void Topics_with_the_same_values_keep_the_subscription()
    {
        // Arrange
        var cut = this.Show(topics: [Orders, new ChangeTopic(CustomersChannel, "7")]);

        // Act
        cut.Render(parameters => parameters
            .Add(island => island.Topics, [new ChangeTopic(CustomersChannel, "7"), new ChangeTopic(OrdersChannel)])
            .Add(island => island.Position, 0));

        // Assert
        _signals.Subscriptions.ShouldBe(1);
        _signals.Ended.ShouldBe(0);
        _navigation.Refreshes.ShouldBe(0);
    }

    [Fact]
    public async Task A_new_position_that_the_topics_have_passed_refreshes_and_one_they_have_not_passed_does_not()
    {
        // Arrange
        var cut = this.Show(coalesce: TimeSpan.Zero);
        _signals.Hub.Publish(Orders);
        _signals.Hub.Publish(Orders);
        await _signals.WaitForHandled(2).Guarded();
        var position = _signals.Hub.Position;

        // Act
        cut.Render(parameters => parameters.Add(island => island.Position, position - 1));
        var afterAStalePosition = _navigation.Refreshes;
        cut.Render(parameters => parameters.Add(island => island.Position, position));

        // Assert
        afterAStalePosition.ShouldBe(3);
        _navigation.Refreshes.ShouldBe(3);
    }

    [Fact]
    public async Task The_same_position_is_not_checked_again()
    {
        // Arrange
        var cut = this.Show(coalesce: TimeSpan.Zero);
        _signals.Hub.Publish(Orders);
        await _signals.WaitForHandled(1).Guarded();

        // Act
        cut.Render(parameters => parameters.Add(island => island.Position, 0));

        // Assert
        _navigation.Refreshes.ShouldBe(1);
    }

    [Fact]
    public async Task A_change_of_another_channel_or_another_key_during_the_first_load_does_not_refresh()
    {
        // Arrange
        var position = _signals.Hub.Position;
        _signals.Hub.Publish(Customers);
        _signals.Hub.Publish(new ChangeTopic(OrdersChannel, "2"));

        // Act
        var cut = this.Show(position, [new ChangeTopic(OrdersChannel, "1")]);
        await cut.InvokeAsync(() => { });

        // Assert
        _navigation.Refreshes.ShouldBe(0);
    }

    [Fact]
    public async Task A_change_of_the_watched_key_during_the_first_load_refreshes_once()
    {
        // Arrange
        var position = _signals.Hub.Position;
        _signals.Hub.Publish(Customers);
        _signals.Hub.Publish(new ChangeTopic(OrdersChannel, "1"));

        // Act
        var cut = this.Show(position, [new ChangeTopic(OrdersChannel, "1")]);
        _time.Advance(Window);
        await cut.InvokeAsync(() => { });

        // Assert
        _navigation.Refreshes.ShouldBe(1);
    }

    [Fact]
    public async Task Topics_changed_to_ones_that_changed_since_the_position_refresh()
    {
        // Arrange
        var cut = this.Show();
        _signals.Hub.Publish(Customers);

        // Act
        cut.Render(parameters => parameters.Add(island => island.Topics, [Customers]));
        _time.Advance(Window);
        await cut.InvokeAsync(() => { });

        // Assert
        _navigation.Refreshes.ShouldBe(1);
    }

    [Fact]
    public async Task A_busy_host_does_not_refresh_a_page_whose_own_topics_are_quiet()
    {
        // Arrange
        ChangeTopic[] watched = [new ChangeTopic(OrdersChannel, "1")];
        _signals.Hub.Publish(Customers);
        var cut = this.Show(_signals.Hub.Position, watched);

        // Act
        for (var cycle = 0; cycle < 5; cycle++)
        {
            var position = _signals.Hub.Position;
            for (var signal = 0; signal < 50; signal++)
            {
                _signals.Hub.Publish(Customers);
                _signals.Hub.Publish(new ChangeTopic(OrdersChannel, "2"));
            }

            cut.Render(parameters => parameters.Add(island => island.Topics, watched).Add(island => island.Position, position));
            _time.Advance(Window);
        }

        await cut.InvokeAsync(() => { });

        // Assert
        _navigation.Refreshes.ShouldBe(0);
        _signals.Handled.ShouldBe(0);
        _signals.Subscriptions.ShouldBe(1);
    }

    [Fact]
    public async Task The_fallback_interval_refreshes_without_a_signal_and_starts_again()
    {
        // Arrange
        this.Show();

        // Act
        _time.Advance(Fallback);
        await _navigation.WaitForRefreshes(1).Guarded();
        _time.Advance(Fallback);
        await _navigation.WaitForRefreshes(2).Guarded();

        // Assert
        _navigation.Refreshes.ShouldBe(2);
    }

    [Fact]
    public async Task A_refresh_after_a_signal_starts_the_fallback_interval_again()
    {
        // Arrange
        var cut = this.Show();
        _time.Advance(Fallback / 2);
        _signals.Hub.Publish(Orders);
        await _navigation.WaitForRefreshes(1).Guarded();

        // Act
        _time.Advance(Fallback / 2);
        await cut.InvokeAsync(() => { });
        var whenTheFirstIntervalWouldHaveEnded = _navigation.Refreshes;
        _time.Advance(Fallback / 2);
        await _navigation.WaitForRefreshes(2).Guarded();

        // Assert
        whenTheFirstIntervalWouldHaveEnded.ShouldBe(1);
        _navigation.Refreshes.ShouldBe(2);
    }

    [Fact]
    public async Task An_infinite_fallback_interval_turns_the_fallback_off()
    {
        // Arrange
        var cut = this.Show(fallback: Timeout.InfiniteTimeSpan);

        // Act
        _time.Advance(TimeSpan.FromDays(1));
        await cut.InvokeAsync(() => { });

        // Assert
        _time.PendingTimers.ShouldBe(0);
        _navigation.Refreshes.ShouldBe(0);
    }

    [Fact]
    public async Task A_changed_fallback_interval_is_used_from_then_on()
    {
        // Arrange
        var cut = this.Show();

        // Act
        cut.Render(parameters => parameters.Add(island => island.FallbackInterval, Fallback / 4));
        _time.Advance(Fallback / 4);
        await _navigation.WaitForRefreshes(1).Guarded();

        // Assert
        _navigation.Refreshes.ShouldBe(1);
    }

    [Fact]
    public async Task Disposal_ends_the_subscription_and_the_timers_and_later_signals_do_nothing()
    {
        // Arrange
        this.Show();
        _signals.Hub.Publish(Orders);
        await _navigation.WaitForRefreshes(1).Guarded();
        await _signals.WaitForHandled(1).Guarded();
        var timersBefore = _time.PendingTimers;

        // Act
        await DisposeComponentsAsync();
        _signals.Hub.Publish(Orders);
        await _signals.LatestHandler!(ChangeSignal.CatchUp, Xunit.TestContext.Current.CancellationToken);
        _time.Advance(Fallback);

        // Assert
        timersBefore.ShouldBe(2);
        _time.PendingTimers.ShouldBe(0);
        _signals.Ended.ShouldBe(1);
        _navigation.Refreshes.ShouldBe(1);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_refresh_after_the_circuit_is_gone_is_ignored(bool disconnected)
    {
        // Arrange
        _navigation.Failure = disconnected ? new JSDisconnectedException("The circuit is gone.") : new ObjectDisposedException("Renderer");
        this.Show();

        // Act
        _signals.Hub.Publish(Orders);
        await _signals.WaitForHandled(1).Guarded();

        // Assert
        _navigation.Refreshes.ShouldBe(1);
        _logger.Records.ShouldBeEmpty();
        _hubLogger.Records.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_refresh_that_the_end_of_the_circuit_cancels_is_ignored()
    {
        // Arrange
        _navigation.Failure = new TaskCanceledException("The circuit ended.");
        this.Show();

        // Act
        _signals.Hub.Publish(Orders);
        await _signals.WaitForHandled(1).Guarded();

        // Assert
        _navigation.Refreshes.ShouldBe(1);
        _logger.Records.ShouldBeEmpty();
        _hubLogger.Records.ShouldBeEmpty();
    }

    [Fact]
    public async Task Another_failure_of_a_refresh_is_logged_and_the_island_goes_on()
    {
        // Arrange
        this.Show();
        var failure = new InvalidOperationException("No renderer.");
        _navigation.Failure = failure;

        // Act
        _signals.Hub.Publish(Orders);
        await _signals.WaitForHandled(1).Guarded();
        _navigation.Failure = null;
        _time.Advance(Fallback);
        await _navigation.WaitForRefreshes(2).Guarded();

        // Assert
        var record = _logger.Records.ShouldHaveSingleItem();
        record.Level.ShouldBe(LogLevel.Error);
        record.EventId.Id.ShouldBe(7002);
        record.EventId.Name.ShouldBe("LiveRefreshFailed");
        record.Exception.ShouldBeSameAs(failure);
        record.State.ShouldContain(new KeyValuePair<string, object?>("ErrorType", typeof(InvalidOperationException).FullName));
        record.Message.ShouldNotContain("No renderer.", StringComparison.Ordinal);
    }

    [Fact]
    public void A_host_that_is_stopping_does_not_fail_the_first_render()
    {
        // Arrange
        _signals.Hub.Dispose();

        // Act
        var cut = this.Show();

        // Assert
        cut.Markup.ShouldBeEmpty();
        _navigation.Refreshes.ShouldBe(0);
    }

    [Fact]
    public void An_island_without_a_topic_is_refused()
    {
        // Act
        var render = () => this.Show(topics: []);

        // Assert
        render.ShouldThrow<InvalidOperationException>().Message.ShouldContain(nameof(LiveRefresh.Topics), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    public void A_fallback_interval_that_is_not_positive_is_refused(int seconds)
    {
        // Act
        var render = () => this.Show(fallback: TimeSpan.FromSeconds(seconds));

        // Assert
        render.ShouldThrow<InvalidOperationException>().Message.ShouldContain(nameof(LiveRefresh.FallbackInterval), StringComparison.Ordinal);
    }

    [Fact]
    public void A_negative_position_is_refused()
    {
        // Act
        var render = () => this.Show(position: -1);

        // Assert
        render.ShouldThrow<InvalidOperationException>().Message.ShouldContain(nameof(LiveRefresh.Position), StringComparison.Ordinal);
    }

    [Fact]
    public void A_negative_window_is_refused()
    {
        // Act
        var render = () => this.Show(coalesce: TimeSpan.FromMilliseconds(-1));

        // Assert
        render.ShouldThrow<InvalidOperationException>().Message.ShouldContain(nameof(LiveRefresh.Coalesce), StringComparison.Ordinal);
    }

    [Fact]
    public void The_defaults_are_a_minute_of_fallback_and_half_a_second_of_window()
    {
        // Act
        var cut = Render<LiveRefresh>(parameters => parameters.Add(island => island.Topics, [Orders]));

        // Assert
        cut.Instance.FallbackInterval.ShouldBe(TimeSpan.FromSeconds(60));
        cut.Instance.Coalesce.ShouldBe(TimeSpan.FromMilliseconds(500));
        cut.Instance.Position.ShouldBe(0);
    }

    [Fact]
    public void The_parameters_survive_the_serialization_of_an_interactive_root_component()
    {
        // Arrange
        IReadOnlyCollection<ChangeTopic> topics = [Orders, new ChangeTopic(CustomersChannel, "7")];

        // Act
        var json = JsonSerializer.Serialize(topics, JsonSerializerOptions.Web);
        var restored = JsonSerializer.Deserialize<IReadOnlyCollection<ChangeTopic>>(json, JsonSerializerOptions.Web);

        // Assert
        restored.ShouldBe(topics);
    }

    [Fact]
    public async Task The_island_asks_its_script_for_the_refresh_and_releases_the_script_when_it_is_disposed()
    {
        // Arrange
        this.Show();

        // Act
        _signals.Hub.Publish(Orders);
        await _signals.WaitForHandled(1).Guarded();
        await DisposeComponentsAsync();
        await _browser.WhenReleased.Guarded();

        // Assert
        _browser.Imports.ShouldBe(1);
        _browser.Requests.ShouldBe([false]);
        _browser.Released.ShouldBe(1);
        _logger.Records.ShouldBeEmpty();
    }

    [Fact]
    public async Task The_fallback_interval_tells_the_script_that_its_request_is_timed()
    {
        // Arrange
        this.Show();

        // Act
        _time.Advance(Fallback);
        await _navigation.WaitForRefreshes(1).Guarded();

        // Assert
        _browser.Requests.ShouldBe([true]);
    }

    [Fact]
    public async Task A_refresh_that_waits_for_a_navigation_in_flight_leaves_the_fallback_interval_running()
    {
        // Arrange
        var cut = this.Show(coalesce: TimeSpan.Zero);
        _browser.InFlight = true;
        _signals.Hub.Publish(Orders);
        await _signals.WaitForHandled(1).Guarded();
        _time.Advance(Fallback / 2);

        // Act
        _signals.Hub.Publish(Orders);
        await _signals.WaitForHandled(2).Guarded();
        _time.Advance(Fallback / 2);
        await cut.InvokeAsync(() => { });
        var whenTheIntervalEnded = _browser.Requests.ToArray();
        _time.Advance(Fallback);
        await cut.InvokeAsync(() => { });

        // Assert
        whenTheIntervalEnded.ShouldBe([false, false, true]);
        _browser.Requests.ShouldBe([false, false, true, true]);
        _navigation.Refreshes.ShouldBe(0);
    }

    [Fact]
    public async Task A_fallback_interval_that_ends_inside_a_window_still_makes_a_timed_request_at_the_end_of_the_window()
    {
        // Arrange
        var cut = this.Show();
        _browser.InFlight = true;
        _signals.Hub.Publish(Orders);
        await _signals.WaitForHandled(1).Guarded();
        _time.Advance(Fallback - (Window / 2));
        _signals.Hub.Publish(Orders);
        await _signals.WaitForHandled(2).Guarded();

        // Act
        _time.Advance(Window / 2);
        await cut.InvokeAsync(() => { });
        var insideTheWindow = _browser.Requests.ToArray();
        _time.Advance(Window / 2);
        await cut.InvokeAsync(() => { });
        var atTheEndOfTheWindow = _browser.Requests.ToArray();
        _time.Advance(Fallback);
        await cut.InvokeAsync(() => { });

        // Assert
        insideTheWindow.ShouldBe([false, false]);
        atTheEndOfTheWindow.ShouldBe([false, false, true]);
        _browser.Requests.ShouldBe([false, false, true, true]);
    }

    [Fact]
    public async Task Without_its_script_the_island_refreshes_the_page_itself_and_logs_that_once()
    {
        // Arrange
        _browser.Missing = true;
        this.Show(coalesce: TimeSpan.Zero);

        // Act
        _signals.Hub.Publish(Orders);
        _signals.Hub.Publish(Orders);
        await _signals.WaitForHandled(2).Guarded();

        // Assert
        _navigation.Refreshes.ShouldBe(2);
        _navigation.ForcedLoads.ShouldBe(0);
        _browser.Imports.ShouldBe(1);
        _browser.Requests.ShouldBeEmpty();
        var record = _logger.Records.ShouldHaveSingleItem();
        record.Level.ShouldBe(LogLevel.Warning);
        record.EventId.Id.ShouldBe(7003);
        record.EventId.Name.ShouldBe("LiveRefreshScriptUnavailable");
        record.Exception.ShouldBeOfType<JSException>();
        record.State.ShouldContain(new KeyValuePair<string, object?>("ErrorType", typeof(JSException).FullName));
    }

    [Fact]
    public async Task An_island_that_is_disposed_while_its_script_loads_does_not_refresh_and_releases_the_script()
    {
        // Arrange
        var position = _signals.Hub.Position;
        _signals.Hub.Publish(Orders);
        _browser.HoldImport();
        this.Show(position);

        // Act
        await DisposeComponentsAsync();
        _browser.ReleaseImport();
        await _browser.WhenReleased.Guarded();
        await Renderer.Dispatcher.InvokeAsync(() => { });

        // Assert
        _navigation.Refreshes.ShouldBe(0);
        _browser.Requests.ShouldBeEmpty();
        _browser.Released.ShouldBe(1);
    }

    [Fact]
    public async Task A_circuit_that_is_gone_when_the_island_is_disposed_does_not_fail_the_disposal()
    {
        // Arrange
        _browser.Disconnected = true;
        this.Show();

        // Act
        await DisposeComponentsAsync();
        await _browser.WhenReleased.Guarded();

        // Assert
        _browser.Released.ShouldBe(1);
        _logger.Records.ShouldBeEmpty();
    }
}
