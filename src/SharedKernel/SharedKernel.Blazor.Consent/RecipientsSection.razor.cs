using SharedKernel.Privacy;

namespace SharedKernel.Blazor.Consent;

/// <summary>The section of the privacy notice that lists each processor the <see cref="PrivacyCatalog" /> declares, with its region and its own privacy notice.</summary>
public sealed partial class RecipientsSection
{
    private IReadOnlyList<ProcessorDeclaration> _processors = [];

    /// <inheritdoc />
    protected override void OnParametersSet()
    {
        base.OnParametersSet();
        _processors = Processors();
    }
}
