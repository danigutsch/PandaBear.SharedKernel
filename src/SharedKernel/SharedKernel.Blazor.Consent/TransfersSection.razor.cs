using SharedKernel.Privacy;

namespace SharedKernel.Blazor.Consent;

/// <summary>
/// The section of the privacy notice that names the safeguard of each transfer: of each declared processor outside the operator's
/// regions, then of each other configured transfer. It renders nothing when there is neither.
/// </summary>
public sealed partial class TransfersSection
{
    private IReadOnlyList<(string? Destination, DataTransfer? Transfer)> _transfers = [];

    /// <inheritdoc />
    protected override void OnParametersSet()
    {
        base.OnParametersSet();
        var declared = Processors()
            .Where(Profile.IsTransfer)
            .Select(processor => ((string?)$"{processor.Recipient}, {Words.DeclaredText(processor.Region)}", Profile.FindTransfer(processor)))
            .ToArray();
        var others = Profile.Transfers
            .Except(declared.Select(static item => item.Item2).OfType<DataTransfer>())
            .Select(transfer => (transfer.Processor ?? (transfer.Region is { } region ? Words.DeclaredText(region) : null), (DataTransfer?)transfer));
        _transfers = [.. declared, .. others];
    }
}
