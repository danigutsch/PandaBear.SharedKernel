using Microsoft.AspNetCore.Components;
using static SharedKernel.Blazor.Tests.ComponentFixtures;

namespace SharedKernel.Blazor.Tests;

/// <summary>Tests the logging error boundary.</summary>
[Testing.TestScope(Testing.TestScope.Unit)]
public sealed class RecoveryErrorBoundaryTests : BunitContext
{
    private readonly RecordingFailureReporter _reporter = new();

    /// <summary>Initializes the context with a recording reporter.</summary>
    public RecoveryErrorBoundaryTests() => Services.AddSingleton<IUiFailureReporter>(_reporter);

    [Fact]
    public void Faulting_child_is_reported_and_replaced_by_fixed_recovery_copy_only()
    {
        // Act
        var cut = Render<RecoveryErrorBoundary>(parameters => parameters
            .Add(component => component.RecoveryMessage, "Something went wrong. Reload the page.")
            .Add(component => component.OperationName, "app.root")
            .Add(component => component.ChildContent, ThrowingFragment(() => true)));

        // Assert
        var report = _reporter.Reports.ShouldHaveSingleItem();
        report.Operation.ShouldBe("app.root");
        report.Exception.ShouldBeOfType<InvalidOperationException>();
        var alert = cut.Find("[role=alert]");
        alert.TextContent.Trim().ShouldBe("Something went wrong. Reload the page.");
        cut.Markup.ShouldNotContain(ThrowingChild.SecretMessage, StringComparison.Ordinal);
        cut.Markup.ShouldNotContain("at Contoso", StringComparison.Ordinal);
    }

    [Fact]
    public void Healthy_child_is_rendered_without_a_report()
    {
        // Act
        var cut = Render<RecoveryErrorBoundary>(parameters => parameters
            .Add(component => component.RecoveryMessage, "Something went wrong.")
            .Add(component => component.ChildContent, ThrowingFragment(() => false)));

        // Assert
        _reporter.Reports.ShouldBeEmpty();
        cut.FindAll("[role=alert]").ShouldBeEmpty();
    }

    [Fact]
    public void Recover_button_resets_the_boundary_and_renders_the_child_again()
    {
        // Arrange
        var fail = true;
        var cut = Render<RecoveryErrorBoundary>(parameters => parameters
            .Add(component => component.RecoveryMessage, "Something went wrong.")
            .Add(component => component.RecoverLabel, "Try again")
            .Add(component => component.ChildContent, ThrowingFragment(() => fail)));
        fail = false;

        // Act
        cut.Find("button").Click();

        // Assert
        cut.FindAll("[role=alert]").ShouldBeEmpty();
    }

    [Fact]
    public void Without_a_recover_label_no_button_is_rendered()
    {
        // Act
        var cut = Render<RecoveryErrorBoundary>(parameters => parameters
            .Add(component => component.RecoveryMessage, "Something went wrong.")
            .Add(component => component.ChildContent, ThrowingFragment(() => true)));

        // Assert
        cut.FindAll("button").ShouldBeEmpty();
    }

    [Fact]
    public void Focus_moves_to_the_alert_after_a_fault()
    {
        // Act
        var cut = Render<RecoveryErrorBoundary>(parameters => parameters
            .Add(component => component.RecoveryMessage, "Something went wrong.")
            .Add(component => component.ChildContent, ThrowingFragment(() => true)));

        // Assert
        var alert = cut.Find("[role=alert]");
        alert.GetAttribute("tabindex").ShouldBe("-1");
        var target = JSInterop.VerifyFocusAsyncInvoke(1)[0].Arguments[0].ShouldBeOfType<ElementReference>();
        target.Id.ShouldBe(alert.GetAttribute("blazor:elementreference"));
    }

    [Fact]
    public void Focus_moves_to_a_stable_anchor_after_try_again()
    {
        // Arrange
        var fail = true;
        var cut = Render<RecoveryErrorBoundary>(parameters => parameters
            .Add(component => component.RecoveryMessage, "Something went wrong.")
            .Add(component => component.RecoverLabel, "Try again")
            .Add(component => component.ChildContent, ThrowingFragment(() => fail)));
        fail = false;

        // Act
        cut.Find("button").Click();

        // Assert
        var anchor = cut.Find("[data-recovery-anchor]");
        anchor.GetAttribute("tabindex").ShouldBe("-1");
        var invocations = JSInterop.VerifyFocusAsyncInvoke(2);
        var target = invocations[1].Arguments[0].ShouldBeOfType<ElementReference>();
        target.Id.ShouldBe(anchor.GetAttribute("blazor:elementreference"));
    }

    [Fact]
    public void A_path_change_renders_the_child_again_when_asked_to_and_leaves_focus_to_the_new_page()
    {
        // Arrange
        var fail = true;
        var cut = Render<RecoveryErrorBoundary>(parameters => parameters
            .Add(component => component.RecoveryMessage, "Something went wrong.")
            .Add(component => component.RecoverOnNavigation, true)
            .Add(component => component.ChildContent, ThrowingFragment(() => fail)));
        fail = false;

        // Act
        Services.GetRequiredService<NavigationManager>().NavigateTo("/orders");

        // Assert
        cut.WaitForAssertion(() => cut.FindAll("[role=alert]").ShouldBeEmpty());
        cut.FindAll("[data-recovery-anchor]").ShouldBeEmpty();
        JSInterop.VerifyFocusAsyncInvoke(1);
    }

    [Fact]
    public void A_page_that_fails_again_after_a_path_change_is_reported_again()
    {
        // Arrange
        var cut = Render<RecoveryErrorBoundary>(parameters => parameters
            .Add(component => component.RecoveryMessage, "Something went wrong.")
            .Add(component => component.RecoverOnNavigation, true)
            .Add(component => component.ChildContent, ThrowingFragment(() => true)));

        // Act
        Services.GetRequiredService<NavigationManager>().NavigateTo("/orders");

        // Assert
        cut.WaitForAssertion(() => _reporter.Reports.Count.ShouldBe(2));
        cut.Find("[role=alert]").TextContent.Trim().ShouldBe("Something went wrong.");
    }

    [Theory]
    [InlineData("/?page=2")]
    [InlineData("/#details")]
    public void A_change_of_only_the_query_or_the_fragment_keeps_the_recovery_copy(string address)
    {
        // Arrange
        var fail = true;
        var cut = Render<RecoveryErrorBoundary>(parameters => parameters
            .Add(component => component.RecoveryMessage, "Something went wrong.")
            .Add(component => component.RecoverOnNavigation, true)
            .Add(component => component.ChildContent, ThrowingFragment(() => fail)));
        fail = false;

        // Act
        Services.GetRequiredService<NavigationManager>().NavigateTo(address);

        // Assert
        cut.Find("[role=alert]").TextContent.Trim().ShouldBe("Something went wrong.");
    }

    [Fact]
    public void Without_the_option_a_path_change_keeps_the_recovery_copy()
    {
        // Arrange
        var fail = true;
        var cut = Render<RecoveryErrorBoundary>(parameters => parameters
            .Add(component => component.RecoveryMessage, "Something went wrong.")
            .Add(component => component.ChildContent, ThrowingFragment(() => fail)));
        fail = false;

        // Act
        Services.GetRequiredService<NavigationManager>().NavigateTo("/orders");

        // Assert
        cut.Find("[role=alert]").TextContent.Trim().ShouldBe("Something went wrong.");
    }

    [Fact]
    public async Task A_disposed_boundary_no_longer_follows_navigation()
    {
        // Arrange
        Render<RecoveryErrorBoundary>(parameters => parameters
            .Add(component => component.RecoveryMessage, "Something went wrong.")
            .Add(component => component.RecoverOnNavigation, true)
            .Add(component => component.ChildContent, ThrowingFragment(() => true)));
        await DisposeComponentsAsync();

        // Act
        Services.GetRequiredService<NavigationManager>().NavigateTo("/orders");

        // Assert
        _reporter.Reports.ShouldHaveSingleItem();
    }

    [Fact]
    public void A_boundary_whose_option_was_turned_off_no_longer_follows_navigation()
    {
        // Arrange
        var fail = true;
        var cut = Render<RecoveryErrorBoundary>(parameters => parameters
            .Add(component => component.RecoveryMessage, "Something went wrong.")
            .Add(component => component.RecoverOnNavigation, true)
            .Add(component => component.ChildContent, ThrowingFragment(() => fail)));
        cut.Render(parameters => parameters.Add(component => component.RecoverOnNavigation, false));
        fail = false;

        // Act
        Services.GetRequiredService<NavigationManager>().NavigateTo("/orders");

        // Assert
        cut.Find("[role=alert]").TextContent.Trim().ShouldBe("Something went wrong.");
    }
}
