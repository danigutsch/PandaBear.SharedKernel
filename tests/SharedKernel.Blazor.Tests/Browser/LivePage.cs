using System.Globalization;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.WebUtilities;
using SharedKernel.ChangeSignals;

namespace SharedKernel.Blazor.Tests.Browser;

/// <summary>
/// A statically rendered page with the live refresh island and an enhanced form, as an application writes one. The form's handler adds
/// a note, which publishes the change signal the page listens to, and redirects to the page with a <c>said</c> query value, which the
/// page shows as the result. The page shows the notes and the revision of the data. The text field is kept across enhanced updates
/// until the form has added a note. It is the root component of its host.
/// </summary>
[Route(Path)]
public sealed class LivePage : ComponentBase
{
    /// <summary>The path of the page.</summary>
    public const string Path = "/notes";

    /// <summary>The id of the result of the last post.</summary>
    public const string ResultId = "result";

    /// <summary>The id of the revision of the data.</summary>
    public const string RevisionId = "revision";

    /// <summary>The id of the list of notes.</summary>
    public const string NotesId = "notes";

    /// <summary>The id of the text field, which is kept across enhanced updates.</summary>
    public const string TextId = "text";

    /// <summary>The id of a field that is not kept.</summary>
    public const string PlainId = "plain";

    /// <summary>The id of the button that posts the form.</summary>
    public const string AddId = "add";

    private const string FormName = "add";
    private const string ResultQuery = "said";

    private static readonly ChangeTopic[] Topics = [LiveNotes.Topic];
    private IReadOnlyList<string> _notes = [];
    private long _position;
    private int _revision;

    /// <summary>Gets or sets the navigation manager, which gives the request's address and redirects.</summary>
    [Inject]
    public NavigationManager Navigation { get; set; } = default!;

    /// <summary>Gets or sets the change signals, for the position of the page.</summary>
    [Inject]
    public IChangeSignals Signals { get; set; } = default!;

    /// <summary>Gets or sets the data.</summary>
    [Inject]
    internal LiveNotes Notes { get; set; } = default!;

    /// <summary>Gets or sets the request, which carries the posted form.</summary>
    [CascadingParameter]
    public HttpContext? Context { get; set; }

    /// <inheritdoc />
    protected override void OnInitialized()
    {
        _position = Signals.Position;
        _notes = Notes.All;
        _revision = Notes.Revision;
    }

    /// <inheritdoc />
    protected override void BuildRenderTree(RenderTreeBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.AddMarkupContent(0, "<!DOCTYPE html>");
        builder.OpenElement(1, "html");
        builder.AddAttribute(2, "lang", "en");
        builder.AddMarkupContent(3, "<head><meta charset=\"utf-8\"><title>Notes</title><base href=\"/\"></head>");
        builder.OpenElement(4, "body");
        builder.OpenComponent<InteractiveMarker>(5);
        builder.AddComponentRenderMode(RenderMode.InteractiveServer);
        builder.CloseComponent();
        builder.OpenComponent<LiveRefresh>(6);
        builder.AddComponentParameter(7, nameof(LiveRefresh.Topics), Topics);
        builder.AddComponentParameter(8, nameof(LiveRefresh.Position), _position);
        builder.AddComponentParameter(9, nameof(LiveRefresh.FallbackInterval), Timeout.InfiniteTimeSpan);
        builder.AddComponentRenderMode(RenderMode.InteractiveServer);
        builder.CloseComponent();
        if (QueryHelpers.ParseQuery(new Uri(Navigation.Uri).Query).TryGetValue(ResultQuery, out var said))
        {
            builder.OpenElement(10, "p");
            builder.AddAttribute(11, "id", ResultId);
            builder.AddAttribute(12, "role", "status");
            builder.AddContent(13, said.ToString());
            builder.CloseElement();
        }

        builder.OpenElement(14, "p");
        builder.AddAttribute(15, "id", RevisionId);
        builder.AddContent(16, _revision.ToString(CultureInfo.InvariantCulture));
        builder.CloseElement();
        builder.OpenElement(17, "ul");
        builder.AddAttribute(18, "id", NotesId);
        foreach (var (position, note) in _notes.Index())
        {
            builder.OpenElement(19, "li");
            builder.SetKey(position);
            builder.AddContent(20, note);
            builder.CloseElement();
        }

        builder.CloseElement();
        AddForm(builder);
        builder.AddMarkupContent(40, "<script src=\"_framework/blazor.web.js\"></script>");
        builder.CloseElement();
        builder.CloseElement();
    }

    private void AddForm(RenderTreeBuilder builder)
    {
        builder.OpenElement(21, "form");
        builder.AddAttribute(22, "method", "post");
        builder.AddAttribute(23, "data-enhance", true);
        builder.AddAttribute(24, "onsubmit", EventCallback.Factory.Create(this, Add));
        builder.AddNamedEvent("onsubmit", FormName);
        builder.OpenComponent<AntiforgeryToken>(25);
        builder.CloseComponent();
        builder.OpenElement(26, "input");
        builder.AddAttribute(27, "id", TextId);
        builder.AddAttribute(28, "name", TextId);
        builder.AddAttribute(29, "aria-label", "Note");
        builder.AddAttribute(30, "data-permanent", _notes.Count.ToString(CultureInfo.InvariantCulture));
        builder.CloseElement();
        builder.OpenElement(31, "input");
        builder.AddAttribute(32, "id", PlainId);
        builder.AddAttribute(33, "name", PlainId);
        builder.AddAttribute(34, "aria-label", "Remark");
        builder.CloseElement();
        builder.OpenElement(35, "button");
        builder.AddAttribute(36, "id", AddId);
        builder.AddAttribute(37, "type", "submit");
        builder.AddContent(38, "Add");
        builder.CloseElement();
        builder.CloseElement();
    }

    private async Task Add()
    {
        var text = Context?.Request.Form[TextId].ToString() ?? string.Empty;
        Notes.Add(text);
        await Notes.Released;
        Navigation.NavigateTo(Path + "?" + ResultQuery + "=" + Uri.EscapeDataString("Saved " + text));
    }
}
