using Microsoft.AspNetCore.Components;

namespace SharedKernel.Blazor.Tests;

/// <summary>Tests the modal confirmation dialog.</summary>
[Testing.TestScope(Testing.TestScope.Unit)]
public sealed class ConfirmDialogTests : BunitContext
{
    [Fact]
    public void Nothing_is_rendered_until_it_asks()
    {
        // Arrange & Act
        var cut = Render<ConfirmDialog>();

        // Assert
        cut.Markup.Trim().ShouldBeEmpty();
        cut.Instance.IsOpen.ShouldBeFalse();
    }

    [Fact]
    public void An_open_dialog_is_a_labelled_modal_and_focus_starts_on_the_declining_button()
    {
        // Arrange
        var cut = Render<ConfirmDialog>(parameters => parameters.AddUnmatched("class", "mine"));

        // Act
        _ = cut.InvokeAsync(async () => await cut.Instance.Ask(ConfirmDialogTestRequests.Delete(destructive: true)));

        // Assert
        var dialog = cut.Find("[role=dialog]");
        dialog.GetAttribute("aria-modal").ShouldBe("true");
        dialog.GetAttribute("class").ShouldBe("confirm-dialog");
        cut.Find("#" + dialog.GetAttribute("aria-labelledby")).TextContent.ShouldBe("Delete tour");
        cut.Find("#" + dialog.GetAttribute("aria-describedby")).TextContent.ShouldBe("Delete the tour?");
        cut.Find(".confirm-dialog__confirm").GetAttribute("class").ShouldContain("--danger", StringComparison.Ordinal);
        var focused = JSInterop.VerifyFocusAsyncInvoke(1)[0].Arguments[0].ShouldBeOfType<ElementReference>();
        focused.Id.ShouldBe(cut.Find(".confirm-dialog__cancel").GetAttribute("blazor:elementreference"));
    }

    [Fact]
    public async Task Confirming_answers_true_and_closes()
    {
        // Arrange
        var cut = Render<ConfirmDialog>();
        var answer = cut.InvokeAsync(async () => await cut.Instance.Ask(ConfirmDialogTestRequests.Delete()));

        // Act
        await cut.Find(".confirm-dialog__confirm").ClickAsync();

        // Assert
        var answered1 = await answer;
        answered1.ShouldBeTrue();
        cut.Markup.Trim().ShouldBeEmpty();
    }

    [Theory]
    [InlineData("cancel")]
    [InlineData("close")]
    [InlineData("escape")]
    public async Task Declining_in_any_way_answers_false(string how)
    {
        // Arrange
        var cut = Render<ConfirmDialog>();
        var answer = cut.InvokeAsync(async () => await cut.Instance.Ask(ConfirmDialogTestRequests.Delete()));

        // Act
        if (how == "escape")
        {
            await cut.Find("[role=dialog]").KeyDownAsync(new Microsoft.AspNetCore.Components.Web.KeyboardEventArgs { Key = "Escape" });
        }
        else
        {
            await cut.Find(how == "cancel" ? ".confirm-dialog__cancel" : ".confirm-dialog__close").ClickAsync();
        }

        // Assert
        var answered2 = await answer;
        answered2.ShouldBeFalse();
        cut.Markup.Trim().ShouldBeEmpty();
    }

    [Fact]
    public async Task Another_key_keeps_the_dialog_open()
    {
        // Arrange
        var cut = Render<ConfirmDialog>();
        var answer = cut.InvokeAsync(async () => await cut.Instance.Ask(ConfirmDialogTestRequests.Delete()));

        // Act
        await cut.Find("[role=dialog]").KeyDownAsync(new Microsoft.AspNetCore.Components.Web.KeyboardEventArgs { Key = "a" });

        // Assert
        cut.Instance.IsOpen.ShouldBeTrue();
        answer.IsCompleted.ShouldBeFalse();
        await cut.InvokeAsync(cut.Instance.Dispose);
        var answered3 = await answer;
        answered3.ShouldBeFalse();
    }

    [Fact]
    public async Task The_guards_keep_focus_inside_the_dialog()
    {
        // Arrange
        var cut = Render<ConfirmDialog>();
        _ = cut.InvokeAsync(async () => await cut.Instance.Ask(ConfirmDialogTestRequests.Delete()));
        JSInterop.VerifyFocusAsyncInvoke(1);
        var guards = cut.FindAll("span[tabindex='0']");

        // Act
        await guards[0].FocusAsync();
        await guards[1].FocusAsync();

        // Assert
        var invocations = JSInterop.VerifyFocusAsyncInvoke(3);
        invocations[1].Arguments[0].ShouldBeOfType<ElementReference>().Id
            .ShouldBe(cut.Find(".confirm-dialog__confirm").GetAttribute("blazor:elementreference"));
        invocations[2].Arguments[0].ShouldBeOfType<ElementReference>().Id
            .ShouldBe(cut.Find(".confirm-dialog__close").GetAttribute("blazor:elementreference"));
    }

    [Fact]
    public async Task Closing_returns_focus_to_the_control_that_opened_it()
    {
        // Arrange
        var opener = new ElementReference("opener-1", new WebElementReferenceContext(JSInterop.JSRuntime));
        var cut = Render<ConfirmDialog>();
        var answer = cut.InvokeAsync(async () => await cut.Instance.Ask(ConfirmDialogTestRequests.Delete(returnTo: opener)));
        JSInterop.VerifyFocusAsyncInvoke(1);

        // Act
        await cut.Find(".confirm-dialog__cancel").ClickAsync();

        // Assert
        await answer;
        var returned = JSInterop.VerifyFocusAsyncInvoke(2)[1].Arguments[0].ShouldBeOfType<ElementReference>();
        returned.Id.ShouldBe("opener-1");
    }

    [Fact]
    public async Task Asking_again_declines_the_earlier_question()
    {
        // Arrange
        var cut = Render<ConfirmDialog>();
        var first = cut.InvokeAsync(async () => await cut.Instance.Ask(ConfirmDialogTestRequests.Delete()));

        // Act
        var second = cut.InvokeAsync(async () => await cut.Instance.Ask(ConfirmDialogTestRequests.Delete()));

        // Assert
        var answered4 = await first;
        answered4.ShouldBeFalse();
        second.IsCompleted.ShouldBeFalse();
        await cut.Find(".confirm-dialog__confirm").ClickAsync();
        var answered5 = await second;
        answered5.ShouldBeTrue();
    }

    [Fact]
    public async Task The_close_text_can_be_localized_and_a_question_is_text_not_markup()
    {
        // Arrange
        var cut = Render<ConfirmDialog>(parameters => parameters.Add(component => component.Texts, new ConfirmDialogTexts { Close = "Fechar" }));

        // Act
        _ = cut.InvokeAsync(async () => await cut.Instance.Ask(ConfirmDialogTestRequests.Delete() with { Message = HostileText.Markup }));

        // Assert
        cut.Find(".confirm-dialog__close").GetAttribute("aria-label").ShouldBe("Fechar");
        cut.FindAll("script, img").ShouldBeEmpty();
        await cut.InvokeAsync(cut.Instance.Dispose);
    }

    [Fact]
    public void A_missing_request_is_refused()
    {
        // Arrange
        var cut = Render<ConfirmDialog>();

        // Act
        Func<object?> ask = () => cut.Instance.Ask(null!);

        // Assert
        ask.ShouldThrow<ArgumentNullException>();
    }
}
