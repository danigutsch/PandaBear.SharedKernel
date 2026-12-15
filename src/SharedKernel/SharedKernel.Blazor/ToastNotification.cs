// Adapted from ViajantesTurismo. See NOTICE.ViajantesTurismo.txt for the MIT license and attribution.

using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;

namespace SharedKernel.Blazor;

/// <summary>
/// Shows short messages that disappear by themselves, such as "Saved", until the user closes them or their time ends. Place one on a
/// page, capture it with <c>@ref</c> and call <see cref="ShowSuccess"/>, <see cref="ShowError"/>, <see cref="ShowWarning"/> or
/// <see cref="ShowInfo"/>.
/// </summary>
/// <remarks>
/// <para>
/// The container is always rendered, so assistive technology already watches it when a toast arrives. An error toast has
/// <c>role="alert"</c>; the others have <c>role="status"</c>. Each toast is a <c>div class="toast toast--{kind}"</c> with a title, a
/// body and a close button; extra attributes, such as <c>class</c>, are applied to the container (<c>class="toast-container"</c> is
/// added to what is passed). It is plain markup: style it with those classes.
/// </para>
/// <para>
/// The time of a toast is measured with the injected <see cref="TimeProvider"/>, and every pending timer is stopped when the component
/// is disposed. A message is text, never markup. Call the show methods on the renderer's synchronization context, as an event handler does.
/// </para>
/// </remarks>
public sealed class ToastNotification : ComponentBase, IDisposable
{
    private readonly List<Toast> _toasts = [];
    private int _nextId = 1;
    private bool _disposed;

    /// <summary>Gets or sets how long a success, warning or information toast stays; five seconds by default.</summary>
    [Parameter]
    public TimeSpan Duration { get; set; } = TimeSpan.FromSeconds(5);

    /// <summary>Gets or sets how long an error toast stays, longer than the others by default (eight seconds) so that it can be read.</summary>
    [Parameter]
    public TimeSpan ErrorDuration { get; set; } = TimeSpan.FromSeconds(8);

    /// <summary>Gets or sets the copy of the toasts; English when <see langword="null"/>.</summary>
    [Parameter]
    public ToastNotificationTexts? Texts { get; set; }

    /// <summary>Gets or sets additional attributes applied to the container.</summary>
    [Parameter(CaptureUnmatchedValues = true)]
    public IReadOnlyDictionary<string, object>? AdditionalAttributes { get; set; }

    /// <summary>Gets the number of toasts that are shown now.</summary>
    public int Count => _toasts.Count;

    [Inject]
    private TimeProvider TimeProvider { get; set; } = default!;

    /// <summary>Shows a success toast.</summary>
    /// <param name="message">The text to show.</param>
    /// <exception cref="ArgumentNullException"><paramref name="message"/> is null.</exception>
    public void ShowSuccess(string message) => Show(ToastKind.Success, message, Duration);

    /// <summary>Shows an error toast, which is announced at once.</summary>
    /// <param name="message">The text to show.</param>
    /// <exception cref="ArgumentNullException"><paramref name="message"/> is null.</exception>
    public void ShowError(string message) => Show(ToastKind.Error, message, ErrorDuration);

    /// <summary>Shows a warning toast.</summary>
    /// <param name="message">The text to show.</param>
    /// <exception cref="ArgumentNullException"><paramref name="message"/> is null.</exception>
    public void ShowWarning(string message) => Show(ToastKind.Warning, message, Duration);

    /// <summary>Shows an information toast.</summary>
    /// <param name="message">The text to show.</param>
    /// <exception cref="ArgumentNullException"><paramref name="message"/> is null.</exception>
    public void ShowInfo(string message) => Show(ToastKind.Info, message, Duration);

    /// <summary>Shows a toast of any kind for a given time.</summary>
    /// <param name="kind">The kind of toast.</param>
    /// <param name="message">The text to show.</param>
    /// <param name="duration">How long it stays; it must be positive.</param>
    /// <exception cref="ArgumentNullException"><paramref name="message"/> is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="duration"/> is zero or negative.</exception>
    public void Show(ToastKind kind, string message, TimeSpan duration)
    {
        ArgumentNullException.ThrowIfNull(message);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(duration, TimeSpan.Zero);
        if (_disposed)
        {
            return;
        }

        var toast = new Toast(_nextId++, kind, message);
        var id = toast.Id;
        toast.Timer = TimeProvider.CreateTimer(_ => _ = InvokeAsync(() => Close(id)), null, duration, Timeout.InfiniteTimeSpan);
        _toasts.Add(toast);
        StateHasChanged();
    }

    /// <inheritdoc />
    public void Dispose()
    {
        _disposed = true;
        foreach (var toast in _toasts)
        {
            toast.Timer?.Dispose();
        }

        _toasts.Clear();
    }

    /// <inheritdoc />
    protected override void BuildRenderTree(RenderTreeBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        var texts = Texts ?? new ToastNotificationTexts();
        builder.OpenElement(0, "div");
        builder.AddMultipleAttributes(1, AdditionalAttributes);
        builder.AddAttribute(2, "class", "toast-container");
        foreach (var toast in _toasts)
        {
            builder.OpenElement(3, "div");
            builder.SetKey(toast.Id);
            builder.AddAttribute(4, "class", "toast toast--" + KindName(toast.Kind));
            builder.AddAttribute(5, "role", toast.Kind == ToastKind.Error ? "alert" : "status");
            builder.AddAttribute(6, "aria-atomic", "true");
            builder.OpenElement(7, "div");
            builder.AddAttribute(8, "class", "toast__header");
            builder.OpenElement(9, "strong");
            builder.AddContent(10, Title(texts, toast.Kind));
            builder.CloseElement();
            builder.OpenElement(11, "button");
            builder.AddAttribute(12, "type", "button");
            builder.AddAttribute(13, "class", "toast__close");
            builder.AddAttribute(14, "aria-label", texts.Close);
            var id = toast.Id;
            builder.AddAttribute(15, "onclick", EventCallback.Factory.Create(this, () => Close(id)));
            builder.CloseElement();
            builder.CloseElement();
            builder.OpenElement(16, "div");
            builder.AddAttribute(17, "class", "toast__body");
            builder.AddContent(18, toast.Message);
            builder.CloseElement();
            builder.CloseElement();
        }

        builder.CloseElement();
    }

    private static string KindName(ToastKind kind) => kind switch
    {
        ToastKind.Success => "success",
        ToastKind.Error => "error",
        ToastKind.Warning => "warning",
        _ => "info",
    };

    private static string Title(ToastNotificationTexts texts, ToastKind kind) => kind switch
    {
        ToastKind.Success => texts.SuccessTitle,
        ToastKind.Error => texts.ErrorTitle,
        ToastKind.Warning => texts.WarningTitle,
        _ => texts.InfoTitle,
    };

    private void Close(int id)
    {
        var toast = _toasts.Find(candidate => candidate.Id == id);
        if (toast is null)
        {
            return;
        }

        toast.Timer?.Dispose();
        _toasts.Remove(toast);
        StateHasChanged();
    }

    private sealed class Toast(int id, ToastKind kind, string message)
    {
        public int Id { get; } = id;

        public ToastKind Kind { get; } = kind;

        public string Message { get; } = message;

        public ITimer? Timer { get; set; }
    }
}
