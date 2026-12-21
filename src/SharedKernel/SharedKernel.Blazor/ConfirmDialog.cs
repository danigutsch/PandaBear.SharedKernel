// Adapted from ViajantesTurismo. See NOTICE.ViajantesTurismo.txt for the MIT license and attribution.

using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.AspNetCore.Components.Web;

namespace SharedKernel.Blazor;

/// <summary>
/// A modal "are you sure" dialog that a page opens from code and awaits, for a decision that is not tied to one row (for a row, see
/// <see cref="ConfirmationState{TKey}"/>). Place one on a page, capture it with <c>@ref</c> and <c>await</c> <see cref="Ask"/>.
/// </summary>
/// <remarks>
/// <para>
/// It renders a <c>div role="dialog" aria-modal="true"</c> named by its title and described by its message, over a backdrop. Focus
/// starts on the declining button, so the harmless choice is the one that Enter takes. Focus is trapped: Tab from the last control
/// goes to the first and Shift+Tab from the first goes to the last, with two focusable guards that move focus on arrival, because
/// Blazor cannot cancel a key press from the server. Escape and the close button decline. When the dialog closes, focus returns to
/// <see cref="ConfirmDialogRequest.ReturnFocusTo"/> if the caller gave it.
/// </para>
/// <para>
/// Asking again while a dialog is open declines the earlier question. Disposing the component declines it too, so no caller waits
/// forever. Extra attributes, such as <c>class</c>, are applied to the dialog. Use it on the renderer's synchronization context.
/// </para>
/// </remarks>
public sealed class ConfirmDialog : ComponentBase, IDisposable
{
    private readonly string _titleId = "confirm-dialog-title-" + Guid.NewGuid().ToString("N");
    private readonly string _messageId = "confirm-dialog-message-" + Guid.NewGuid().ToString("N");
    private ConfirmDialogRequest? _request;
    private TaskCompletionSource<bool>? _decision;
    private ElementReference _closeButton;
    private ElementReference _cancelButton;
    private ElementReference _confirmButton;
    private ElementReference? _returnFocusTo;
    private bool _focusCancel;

    /// <summary>Gets or sets the copy that is not part of one question; English when <see langword="null"/>.</summary>
    [Parameter]
    public ConfirmDialogTexts? Texts { get; set; }

    /// <summary>Gets or sets additional attributes applied to the dialog.</summary>
    [Parameter(CaptureUnmatchedValues = true)]
    public IReadOnlyDictionary<string, object>? AdditionalAttributes { get; set; }

    /// <summary>Gets whether the dialog is open.</summary>
    public bool IsOpen => _request is not null;

    /// <summary>Opens the dialog and waits for the answer.</summary>
    /// <param name="request">The question.</param>
    /// <returns><see langword="true"/> when the user confirmed; <see langword="false"/> when the user declined, pressed Escape, or the dialog was asked again or disposed.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="request"/> is null.</exception>
    public Task<bool> Ask(ConfirmDialogRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);

        _decision?.TrySetResult(false);
        _request = request;
        _returnFocusTo = request.ReturnFocusTo;
        _focusCancel = true;
        _decision = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        StateHasChanged();
        return _decision.Task;
    }

    /// <inheritdoc />
    public void Dispose() => _decision?.TrySetResult(false);

    /// <inheritdoc />
    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (_focusCancel)
        {
            _focusCancel = false;
            await FocusHelper.TryFocus(_cancelButton).ConfigureAwait(false);
        }
        else if (_request is null && _returnFocusTo is { } target)
        {
            _returnFocusTo = null;
            await FocusHelper.TryFocus(target).ConfigureAwait(false);
        }
    }

    /// <inheritdoc />
    protected override void BuildRenderTree(RenderTreeBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        if (_request is not { } request)
        {
            return;
        }

        var texts = Texts ?? new ConfirmDialogTexts();
        builder.OpenElement(0, "div");
        builder.AddMultipleAttributes(1, AdditionalAttributes);
        builder.AddAttribute(2, "class", "confirm-dialog");
        builder.AddAttribute(3, "role", "dialog");
        builder.AddAttribute(4, "aria-modal", "true");
        builder.AddAttribute(5, "aria-labelledby", _titleId);
        builder.AddAttribute(6, "aria-describedby", _messageId);
        builder.AddAttribute(7, "onkeydown", EventCallback.Factory.Create<KeyboardEventArgs>(this, HandleKeyDown));

        builder.OpenElement(8, "span");
        builder.AddAttribute(9, "tabindex", "0");
        builder.AddAttribute(10, "aria-hidden", "true");
        builder.AddAttribute(11, "onfocus", EventCallback.Factory.Create(this, async () => await FocusHelper.TryFocus(_confirmButton).AsTask().ConfigureAwait(false)));
        builder.CloseElement();

        builder.OpenElement(12, "h2");
        builder.AddAttribute(13, "id", _titleId);
        builder.AddContent(14, request.Title);
        builder.CloseElement();
        builder.OpenElement(15, "button");
        builder.AddAttribute(16, "type", "button");
        builder.AddAttribute(17, "class", "confirm-dialog__close");
        builder.AddAttribute(18, "aria-label", texts.Close);
        builder.AddAttribute(19, "onclick", EventCallback.Factory.Create(this, Decline));
        builder.AddElementReferenceCapture(20, element => _closeButton = element);
        builder.CloseElement();
        builder.OpenElement(21, "p");
        builder.AddAttribute(22, "id", _messageId);
        builder.AddContent(23, request.Message);
        builder.CloseElement();

        builder.OpenElement(24, "button");
        builder.AddAttribute(25, "type", "button");
        builder.AddAttribute(26, "class", "confirm-dialog__cancel");
        builder.AddAttribute(27, "onclick", EventCallback.Factory.Create(this, Decline));
        builder.AddElementReferenceCapture(28, element => _cancelButton = element);
        builder.AddContent(29, request.CancelText);
        builder.CloseElement();
        builder.OpenElement(30, "button");
        builder.AddAttribute(31, "type", "button");
        builder.AddAttribute(32, "class", request.Destructive ? "confirm-dialog__confirm confirm-dialog__confirm--danger" : "confirm-dialog__confirm");
        builder.AddAttribute(33, "onclick", EventCallback.Factory.Create(this, Confirm));
        builder.AddElementReferenceCapture(34, element => _confirmButton = element);
        builder.AddContent(35, request.ConfirmText);
        builder.CloseElement();

        builder.OpenElement(36, "span");
        builder.AddAttribute(37, "tabindex", "0");
        builder.AddAttribute(38, "aria-hidden", "true");
        builder.AddAttribute(39, "onfocus", EventCallback.Factory.Create(this, async () => await FocusHelper.TryFocus(_closeButton).AsTask().ConfigureAwait(false)));
        builder.CloseElement();
        builder.CloseElement();

        builder.OpenElement(40, "div");
        builder.AddAttribute(41, "class", "confirm-dialog__backdrop");
        builder.CloseElement();
    }

    private void HandleKeyDown(KeyboardEventArgs args)
    {
        if (args.Key == "Escape")
        {
            Decline();
        }
    }

    private void Confirm() => Close(true);

    private void Decline() => Close(false);

    private void Close(bool answer)
    {
        _request = null;
        _decision?.TrySetResult(answer);
        _decision = null;
    }
}
