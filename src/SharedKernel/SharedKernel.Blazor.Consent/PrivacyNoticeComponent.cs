using System.Globalization;
using Microsoft.AspNetCore.Components;
using SharedKernel.Privacy;

namespace SharedKernel.Blazor.Consent;

/// <summary>
/// Base class of <see cref="PrivacyNotice" /> and of its sections: the words, the heading level, the class and the attributes of the root
/// element. A section reads the <see cref="OperatorProfile" /> that <c>AddOperatorProfile</c> registers and the
/// <see cref="PrivacyCatalog" />, and needs no HTTP context and no script.
/// </summary>
public abstract class PrivacyNoticeComponent : ComponentBase
{
    /// <summary>Initializes the component; only this package derives from it.</summary>
    private protected PrivacyNoticeComponent()
    {
    }

    /// <summary>Gets or sets the words, or <see langword="null" /> for those of the current UI culture.</summary>
    [Parameter]
    public ConsentTexts? Texts { get; set; }

    /// <summary>Gets or sets the heading level of a section, from 1 to 5; a heading inside a section is one level below it. The default is 2.</summary>
    [Parameter]
    public int HeadingLevel { get; set; } = 2;

    /// <summary>Gets or sets CSS classes added to the root element after the component's own class.</summary>
    [Parameter]
    public string? Class { get; set; }

    /// <summary>Gets or sets additional HTML attributes applied to the root element.</summary>
    [Parameter(CaptureUnmatchedValues = true)]
    public IReadOnlyDictionary<string, object>? AdditionalAttributes { get; set; }

    /// <summary>Gets the operator profile in the texts of the current UI culture.</summary>
    private protected OperatorProfile Profile { get; private set; } = null!;

    [Inject]
    private OperatorProfile ConfiguredProfile { get; set; } = null!;

    /// <summary>Gets the privacy catalog.</summary>
    [Inject]
    private protected PrivacyCatalog Catalog { get; set; } = null!;

    /// <summary>Gets the resolved words.</summary>
    private protected ConsentTexts Words { get; private set; } = null!;

    /// <summary>Gets the class attribute of a section's root element.</summary>
    private protected string SectionClass => WithClass("privacy-notice__section");

    /// <summary>Checks the parameters and resolves the words and the profile.</summary>
    /// <exception cref="InvalidOperationException"><see cref="HeadingLevel" /> is not from 1 to 5.</exception>
    protected override void OnParametersSet()
    {
        if (HeadingLevel is < 1 or > 5)
        {
            throw new InvalidOperationException($"{nameof(HeadingLevel)} must be from 1 to 5.");
        }

        Profile = ConfiguredProfile.For(CultureInfo.CurrentUICulture);
        Words = Texts ?? ConsentTexts.For(CultureInfo.CurrentUICulture);
    }

    /// <summary>Adds <see cref="Class" /> to a component's own class.</summary>
    /// <param name="own">The component's own class.</param>
    /// <returns>The class attribute value.</returns>
    private protected string WithClass(string own) => string.IsNullOrWhiteSpace(Class) ? own : own + " " + Class;

    /// <summary>Renders the heading that names a section.</summary>
    /// <param name="id">The element id.</param>
    /// <param name="key">The key of the text.</param>
    /// <returns>The markup.</returns>
    private protected RenderFragment Title(string id, string key) => Heading(HeadingLevel, "privacy-notice__title", id, Words.Get(key));

    /// <summary>Renders a heading inside a section.</summary>
    /// <param name="text">The text.</param>
    /// <returns>The markup.</returns>
    private protected RenderFragment Subtitle(string text) => Heading(HeadingLevel + 1, "privacy-notice__subtitle", null, text);

    /// <summary>Renders a configured value, or a visible marker when it is missing.</summary>
    /// <param name="value">The value.</param>
    /// <returns>The markup.</returns>
    private protected RenderFragment Value(string? value) => builder =>
    {
        if (!string.IsNullOrWhiteSpace(value))
        {
            builder.AddContent(0, value);
            return;
        }

        builder.OpenElement(1, "mark");
        builder.AddAttribute(2, "class", "privacy-notice__missing");
        builder.AddContent(3, Words.Get(NoticeKeys.NotConfigured));
        builder.CloseElement();
    };

    /// <summary>Renders a link to an e-mail address, or the marker when it is missing.</summary>
    /// <param name="address">The address.</param>
    /// <returns>The markup.</returns>
    private protected RenderFragment Mail(string? address) =>
        string.IsNullOrWhiteSpace(address) ? Value(null) : Link("mailto:" + address, address);

    /// <summary>Renders a period, or the marker when it is missing.</summary>
    /// <param name="period">The period.</param>
    /// <returns>The markup.</returns>
    private protected RenderFragment Period(TimeSpan? period) => Value(period is { } span ? Words.Lifetime(span) : null);

    /// <summary>Renders a link.</summary>
    /// <param name="address">The address.</param>
    /// <param name="text">The text.</param>
    /// <returns>The markup.</returns>
    private protected static RenderFragment Link(string address, string text) => builder =>
    {
        builder.OpenElement(0, "a");
        builder.AddAttribute(1, "href", address);
        builder.AddAttribute(2, "rel", "noopener noreferrer");
        builder.AddContent(3, text);
        builder.CloseElement();
    };

    /// <summary>Gets the name of a processor, which says so when the operator runs it.</summary>
    /// <param name="processor">The processor.</param>
    /// <returns>The name.</returns>
    private protected string ProcessorName(ProcessorDeclaration processor) =>
        processor.SelfHosted ? Words.Format(ConsentTexts.PolicySelfHosted, processor.Name) : processor.Name;

    /// <summary>Gets each declared processor once per region.</summary>
    /// <returns>The processors.</returns>
    private protected IReadOnlyList<ProcessorDeclaration> Processors() =>
    [
        .. Catalog.Declarations
            .Select(static declaration => declaration.Processor)
            .OfType<ProcessorDeclaration>()
            .DistinctBy(static processor => (processor.Name, processor.Region)),
    ];

    private static RenderFragment Heading(int level, string cssClass, string? id, string text) => builder =>
    {
        builder.OpenElement(0, "h" + level.ToString(CultureInfo.InvariantCulture));
        builder.AddAttribute(1, "id", id);
        builder.AddAttribute(2, "class", cssClass);
        builder.AddContent(3, text);
        builder.CloseElement();
    };
}
