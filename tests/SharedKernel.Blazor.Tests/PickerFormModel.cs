namespace SharedKernel.Blazor.Tests;

/// <summary>The form model that the picker and selector tests bind to.</summary>
public sealed class PickerFormModel
{
    /// <summary>Gets or sets the chosen option key.</summary>
    public int? Choice { get; set; }

    /// <summary>Gets or sets the chosen country code.</summary>
    public string Country { get; set; } = string.Empty;
}
