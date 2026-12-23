namespace SharedKernel.Privacy;

/// <summary>A line that identifies the operator, such as a tax number, a registry entry or the share capital.</summary>
public sealed class IdentificationLine
{
    /// <summary>Gets or sets what the value is, in the words the operator's visitors know, such as <c>Company number</c>.</summary>
    public string? Label { get; set; }

    /// <summary>Gets or sets the value.</summary>
    public string? Value { get; set; }
}
