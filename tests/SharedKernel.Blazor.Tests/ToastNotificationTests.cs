namespace SharedKernel.Blazor.Tests;

/// <summary>Tests the toast notifications.</summary>
[Testing.TestScope(Testing.TestScope.Unit)]
public sealed class ToastNotificationTests : BunitContext
{
    private readonly ManualTimeProvider _time = new();

    /// <summary>Creates the context with a manual clock.</summary>
    public ToastNotificationTests() => Services.AddSingleton<TimeProvider>(_time);

    [Fact]
    public void The_container_is_rendered_before_any_toast_arrives()
    {
        // Arrange & Act
        var cut = Render<ToastNotification>(parameters => parameters.AddUnmatched("data-test", "x"));

        // Assert
        var container = cut.Find("div");
        container.GetAttribute("class").ShouldBe("toast-container");
        container.GetAttribute("data-test").ShouldBe("x");
        cut.FindAll(".toast").ShouldBeEmpty();
    }

    [Fact]
    public async Task An_error_is_announced_at_once_and_the_other_kinds_politely()
    {
        // Arrange
        var cut = Render<ToastNotification>();

        // Act
        await cut.InvokeAsync(() =>
        {
            cut.Instance.ShowError("Failed");
            cut.Instance.ShowSuccess("Saved");
            cut.Instance.ShowWarning("Careful");
            cut.Instance.ShowInfo("FYI");
        });

        // Assert
        var toasts = cut.FindAll(".toast");
        toasts.Count.ShouldBe(4);
        toasts.Select(toast => toast.GetAttribute("role")).ShouldBe(["alert", "status", "status", "status"]);
        toasts.Select(toast => toast.QuerySelector("strong")!.TextContent).ShouldBe(["Error", "Success", "Warning", "Info"]);
        toasts[0].GetAttribute("class").ShouldBe("toast toast--error");
        toasts[0].QuerySelector(".toast__body")!.TextContent.ShouldBe("Failed");
    }

    [Fact]
    public async Task A_toast_leaves_when_its_time_ends_and_an_error_stays_longer()
    {
        // Arrange
        var cut = Render<ToastNotification>();
        await cut.InvokeAsync(() =>
        {
            cut.Instance.ShowSuccess("Saved");
            cut.Instance.ShowError("Failed");
        });

        // Act
        _time.Advance(TimeSpan.FromSeconds(5));
        cut.WaitForState(() => cut.FindAll(".toast").Count == 1);

        // Assert
        cut.Find(".toast").GetAttribute("class").ShouldContain("toast--error", StringComparison.Ordinal);
        _time.Advance(TimeSpan.FromSeconds(3));
        cut.WaitForState(() => cut.FindAll(".toast").Count == 0);
    }

    [Fact]
    public async Task The_close_button_removes_the_toast_and_its_timer()
    {
        // Arrange
        var cut = Render<ToastNotification>();
        await cut.InvokeAsync(() => cut.Instance.ShowSuccess("Saved"));

        // Act
        await cut.Find("button").ClickAsync();

        // Assert
        cut.FindAll(".toast").ShouldBeEmpty();
        _time.PendingTimers.ShouldBe(0);
    }

    [Fact]
    public async Task The_texts_and_the_durations_can_be_changed()
    {
        // Arrange
        var cut = Render<ToastNotification>(parameters => parameters
            .Add(component => component.Texts, new ToastNotificationTexts { SuccessTitle = "Feito", Close = "Fechar" })
            .Add(component => component.Duration, TimeSpan.FromSeconds(1)));

        // Act
        await cut.InvokeAsync(() => cut.Instance.ShowSuccess("Salvo"));

        // Assert
        cut.Find("strong").TextContent.ShouldBe("Feito");
        cut.Find("button").GetAttribute("aria-label").ShouldBe("Fechar");
        _time.Advance(TimeSpan.FromSeconds(1));
        cut.WaitForState(() => cut.FindAll(".toast").Count == 0);
    }

    [Fact]
    public async Task A_message_is_text_and_never_markup()
    {
        // Arrange
        var cut = Render<ToastNotification>();

        // Act
        await cut.InvokeAsync(() => cut.Instance.ShowInfo(HostileText.Markup));

        // Assert
        cut.FindAll("script, img").ShouldBeEmpty();
        cut.Find(".toast__body").TextContent.ShouldBe(HostileText.Markup);
    }

    [Fact]
    public async Task Disposing_stops_every_pending_timer_and_later_toasts_are_ignored()
    {
        // Arrange
        var cut = Render<ToastNotification>();
        await cut.InvokeAsync(() => cut.Instance.ShowSuccess("Saved"));
        var instance = cut.Instance;

        // Act
        await cut.InvokeAsync(instance.Dispose);
        await cut.InvokeAsync(() => instance.ShowSuccess("Late"));

        // Assert
        _time.PendingTimers.ShouldBe(0);
        instance.Count.ShouldBe(0);
    }

    [Fact]
    public void A_toast_needs_a_message_and_a_positive_time()
    {
        // Arrange
        var cut = Render<ToastNotification>();

        // Act
        var noMessage = () => cut.Instance.ShowSuccess(null!);
        var noTime = () => cut.Instance.Show(ToastKind.Info, "x", TimeSpan.Zero);

        // Assert
        noMessage.ShouldThrow<ArgumentNullException>();
        noTime.ShouldThrow<ArgumentOutOfRangeException>();
    }
}
