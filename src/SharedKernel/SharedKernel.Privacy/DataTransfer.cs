namespace SharedKernel.Privacy;

/// <summary>The safeguard of a transfer, for one processor or for every processor of a region. Exactly one of <see cref="Processor"/> and <see cref="Region"/> is set.</summary>
public sealed class DataTransfer
{
    /// <summary>Gets or sets the processor, spelled as <see cref="ProcessorDeclaration.Recipient"/>, which covers every declaration of the recipient, or as <see cref="ProcessorDeclaration.Name"/>, which covers that one.</summary>
    public string? Processor { get; set; }

    /// <summary>Gets or sets the region, spelled as <see cref="ProcessorDeclaration.Region"/>.</summary>
    public string? Region { get; set; }

    /// <summary>Gets or sets the safeguard.</summary>
    public TransferSafeguard? Safeguard { get; set; }

    /// <summary>Gets or sets where a copy of the safeguard can be obtained, an absolute <c>https</c> address, or <see langword="null"/> for none.</summary>
    public Uri? CopyAddress { get; set; }
}
